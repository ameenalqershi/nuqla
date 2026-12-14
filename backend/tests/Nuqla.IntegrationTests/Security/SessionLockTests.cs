using System.Net;
using Npgsql;
using Nuqla.Contracts.V1;
using static Nuqla.IntegrationTests.Security.SessionSecuritySupport;

namespace Nuqla.IntegrationTests.Security;

public sealed class SessionLockTests
{
    [PostgresFact]
    public async Task RefreshRechecksExpirationAfterWaitingForTheFamilyLock()
    {
        await using var host = CreateHost();
        await host.InitializeAsync();
        using var client = host.CreateClient();
        client.Timeout = TimeSpan.FromSeconds(30);
        var session = await SignIn(host, client);
        var stored = Assert.Single(await Sessions(host, session.ActorId));
        host.Clock.Now = stored.RefreshExpiresAt.AddSeconds(-1);

        await using var gate = await FamilyLock.Acquire(stored.FamilyId);
        var pending = Refresh(client, session.RefreshToken);
        try
        {
            await gate.WaitForWaiters(1);
            Assert.False(pending.IsCompleted);
            host.Clock.Now = stored.RefreshExpiresAt;
        }
        finally
        {
            await gate.Release();
        }

        await Problem(await pending, HttpStatusCode.Unauthorized, "invalid_or_expired_token");
        var unchanged = Assert.Single(await Sessions(host, session.ActorId));
        Assert.Null(unchanged.UsedAt);
        Assert.Null(unchanged.RevokedAt);
    }

    [PostgresFact]
    public Task LogoutQueuedBeforeRefreshPreventsIssuingAReplacement() => RaceLogoutAndRefresh(refreshFirst: false);

    [PostgresFact]
    public Task RefreshQueuedBeforeLogoutRevokesTheNewReplacement() => RaceLogoutAndRefresh(refreshFirst: true);

    private static async Task RaceLogoutAndRefresh(bool refreshFirst)
    {
        await using var host = CreateHost();
        await host.InitializeAsync();
        using var client = host.CreateClient();
        client.Timeout = TimeSpan.FromSeconds(30);
        var session = await SignIn(host, client);
        var family = Assert.Single(await Sessions(host, session.ActorId)).FamilyId;

        await using var gate = await FamilyLock.Acquire(family);
        Task<HttpResponseMessage> refresh;
        Task<HttpResponseMessage> logout;
        try
        {
            if (refreshFirst)
            {
                refresh = Refresh(client, session.RefreshToken);
                await gate.WaitForWaiters(1);
                logout = Authorized(client, HttpMethod.Post, "/api/v1/auth/logout", session.AccessToken);
            }
            else
            {
                logout = Authorized(client, HttpMethod.Post, "/api/v1/auth/logout", session.AccessToken);
                await gate.WaitForWaiters(1);
                refresh = Refresh(client, session.RefreshToken);
            }
            await gate.WaitForWaiters(2);
            Assert.False(refresh.IsCompleted);
            Assert.False(logout.IsCompleted);
        }
        finally
        {
            await gate.Release();
        }

        var results = await Task.WhenAll(refresh, logout);
        using (var logoutResult = results[1]) Assert.Equal(HttpStatusCode.NoContent, logoutResult.StatusCode);
        Session? replacement = null;
        if (refreshFirst) replacement = await Read<Session>(results[0]);
        else await Problem(results[0], HttpStatusCode.Unauthorized, "invalid_or_expired_token");

        var stored = await Sessions(host, session.ActorId);
        Assert.Equal(refreshFirst ? 2 : 1, stored.Count);
        Assert.All(stored, row =>
        {
            Assert.Equal(family, row.FamilyId);
            Assert.NotNull(row.RevokedAt);
        });
        await Problem(await Profile(client, session.AccessToken), HttpStatusCode.Unauthorized, "authentication_required");
        await Problem(await Refresh(client, session.RefreshToken), HttpStatusCode.Unauthorized, "invalid_or_expired_token");
        if (replacement is not null)
        {
            await Problem(await Profile(client, replacement.AccessToken), HttpStatusCode.Unauthorized, "authentication_required");
            await Problem(await Refresh(client, replacement.RefreshToken), HttpStatusCode.Unauthorized, "invalid_or_expired_token");
        }
    }

    // Hold the real production lock and observe PostgreSQL waiters before releasing
    // it. Task scheduling or a fixed delay alone would not prove lock contention.
    private sealed class FamilyLock(NpgsqlConnection connection, NpgsqlTransaction transaction) : IAsyncDisposable
    {
        private bool released;

        public static async Task<FamilyLock> Acquire(Guid family)
        {
            var connection = new NpgsqlConnection(Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES"));
            await connection.OpenAsync();
            try
            {
                var transaction = await connection.BeginTransactionAsync();
                await using var command = new NpgsqlCommand(
                    "SELECT pg_advisory_xact_lock(hashtextextended(@key, 0))", connection, transaction);
                command.Parameters.AddWithValue("key", "session-family:" + family);
                await command.ExecuteNonQueryAsync();
                return new FamilyLock(connection, transaction);
            }
            catch
            {
                await connection.DisposeAsync();
                throw;
            }
        }

        public async Task WaitForWaiters(int count)
        {
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            await using var observer = new NpgsqlConnection(Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES"));
            await observer.OpenAsync(deadline.Token);
            await using var command = new NpgsqlCommand("""
                SELECT count(*)::integer FROM pg_stat_activity
                WHERE datname = current_database() AND @owner = ANY(pg_blocking_pids(pid))
                """, observer);
            command.Parameters.AddWithValue("owner", connection.ProcessID);
            while ((int)(await command.ExecuteScalarAsync(deadline.Token))! < count)
                await Task.Delay(TimeSpan.FromMilliseconds(20), deadline.Token);
        }

        public async Task Release()
        {
            if (released) return;
            await transaction.RollbackAsync();
            released = true;
        }

        public async ValueTask DisposeAsync()
        {
            await transaction.DisposeAsync();
            await connection.DisposeAsync();
        }
    }
}
