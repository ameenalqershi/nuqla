namespace Nuqla.Application.Common;

/// <summary>Executes a command and its replay record in the same database transaction.</summary>
public interface IIdempotentCommand
{
    Task<T> ExecuteAsync<T>(Guid actor, string operation, string key, object payload,
        string resourceLock, Func<Task<T>> execute, CancellationToken ct);

    /// <summary>The same for a resource that can leave the actor's reach. <paramref name="authorize"/> runs inside the
    /// transaction before the command, and again before a stored answer is given to a repeated request.</summary>
    Task<T> ExecuteAsync<T>(Guid actor, string operation, string key, object payload,
        string resourceLock, Func<Task> authorize, Func<Task<T>> execute, CancellationToken ct) =>
        ExecuteAsync(actor, operation, key, payload, resourceLock, async () => { await authorize(); return await execute(); }, ct);
}
