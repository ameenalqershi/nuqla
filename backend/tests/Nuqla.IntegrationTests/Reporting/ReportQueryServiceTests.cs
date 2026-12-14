using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Application.Reporting;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Reporting;

namespace Nuqla.IntegrationTests.Reporting;

// Application boundary only; concrete source queries require later database qualification.
public sealed class ReportQueryServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 13, 4, 0, 0, TimeSpan.Zero);
    private static readonly ReportRequest Request = new("trips", Now, Now.AddDays(1));
    private static readonly CancellationToken Ct = CancellationToken.None;
    private static AuthenticatedActor Actor() => new(Guid.NewGuid(), Guid.NewGuid(), "control",
        ["adm-01.queryReport", "adm-01.getTripReport"]);

    [Fact]
    public async Task Keyset_pages_have_no_duplicates_and_cursor_is_bound_to_actor_and_filters()
    {
        var rows = new Rows();
        var scope = new Scope();
        var service = new ReportQueryService(rows, scope);
        var actor = Actor();
        var first = await service.QueryAsync(actor, Request, null, 2, Ct);
        Assert.NotNull(first.NextCursor);
        AssertRows(rows.Data.Take(2), first.Items);
        var second = await service.QueryAsync(actor, Request, first.NextCursor, 2, Ct);
        AssertRows(rows.Data.Skip(2), second.Items);
        Assert.Null(second.NextCursor);
        Assert.Equal(3, rows.LastTake);
        Assert.Equal("queryReport", rows.LastOperation);
        var changed = Request with { CityId = Guid.NewGuid() };
        var fault = await Assert.ThrowsAsync<AppFault>(() => service.QueryAsync(actor, changed, first.NextCursor, 2, Ct));
        Assert.Equal(400, fault.Status);
        fault = await Assert.ThrowsAsync<AppFault>(() => service.QueryAsync(Actor(), Request, first.NextCursor, 2, Ct));
        Assert.Equal(400, fault.Status);
        fault = await Assert.ThrowsAsync<AppFault>(() => service.QueryAsync(actor with { SessionId = Guid.NewGuid() }, Request, first.NextCursor, 2, Ct));
        Assert.Equal(400, fault.Status);
        Assert.Equal(2, rows.Calls);
    }

    [Fact]
    public async Task Page_and_cursor_retain_validated_values_when_source_changes_during_scope_recheck()
    {
        var rows = new Rows();
        var metrics = new List<Metric> { new("count", 1, "count") };
        var first = rows.Data[0] with { Metrics = metrics };
        var page = new List<ReportRow> { first, rows.Data[1], rows.Data[2] };
        rows.Override = page;
        var scope = new Scope();
        scope.OnRecheck = () =>
        {
            metrics[0] = new Metric("count", double.NaN, "count");
            page.Clear();
            page.Add(new ReportRow(Guid.NewGuid(), "unvalidated", []));
        };
        var result = await new ReportQueryService(rows, scope).QueryAsync(Actor(), Request, null, 2, Ct);
        Assert.Equal(2, result.Items.Count);
        Assert.Equal(first.Id, result.Items[0].Id);
        Assert.Equal(new Metric("count", 1, "count"), Assert.Single(result.Items[0].Metrics));
        Assert.Equal(rows.Data[1].Id, result.Items[1].Id);
        Assert.StartsWith(rows.Data[1].Id.ToString("N") + ".", result.NextCursor);
        Assert.DoesNotContain(result.Items, row => row.Label == "unvalidated");
        Assert.Throws<NotSupportedException>(() => ((IList<Metric>)result.Items[0].Metrics).Clear());
        Assert.Throws<NotSupportedException>(() => ((IList<ReportRow>)result.Items).Clear());
    }

    [Fact]
    public async Task Scope_revocation_after_validated_read_still_denies_entire_page()
    {
        var rows = new Rows();
        var scope = new Scope();
        scope.OnRecheck = () => scope.Allowed = false;
        var fault = await Assert.ThrowsAsync<AppFault>(() =>
            new ReportQueryService(rows, scope).QueryAsync(Actor(), Request, null, 2, Ct));
        Assert.Equal(403, fault.Status);
        Assert.Equal(1, rows.Calls);
    }

    private static void AssertRows(IEnumerable<ReportRow> expected, IReadOnlyList<ReportRow> actual)
    {
        var values = expected.ToArray();
        Assert.Equal(values.Length, actual.Count);
        for (var i = 0; i < values.Length; i++)
        {
            Assert.Equal(values[i].Id, actual[i].Id);
            Assert.Equal(values[i].Label, actual[i].Label);
            Assert.Equal(values[i].Metrics.AsEnumerable(), actual[i].Metrics.AsEnumerable());
        }
    }

    [Fact]
    public async Task Denies_unauthorized_and_malformed_queries_before_reading_source()
    {
        var rows = new Rows();
        var scope = new Scope();
        var service = new ReportQueryService(rows, scope);
        var actor = Actor();
        Assert.Equal(403, (await Assert.ThrowsAsync<AppFault>(() => service.QueryAsync(actor with { Role = "rider" }, Request, null, 1, Ct))).Status);
        Assert.Equal(403, (await Assert.ThrowsAsync<AppFault>(() => service.QueryAsync(actor with { Permissions = [] }, Request, null, 1, Ct))).Status);
        Assert.Equal(403, (await Assert.ThrowsAsync<AppFault>(() => service.QueryAsync(actor with { Permissions = ["adm-01.createExport"] }, Request, null, 1, Ct))).Status);
        Assert.Equal(400, (await Assert.ThrowsAsync<AppFault>(() => service.QueryAsync(actor, Request, null, 101, Ct))).Status);
        Assert.Equal(400, (await Assert.ThrowsAsync<AppFault>(() => service.QueryAsync(actor, Request, "invalid", 1, Ct))).Status);
        scope.Allowed = false;
        Assert.Equal(403, (await Assert.ThrowsAsync<AppFault>(() => service.QueryAsync(actor, Request, null, 1, Ct))).Status);
        Assert.Equal(0, rows.Calls);
    }

    [Fact]
    public async Task Rejects_duplicate_or_nonfinite_source_results()
    {
        var rows = new Rows { Broken = true };
        var service = new ReportQueryService(rows, new Scope());
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.QueryAsync(Actor(), Request, null, 2, Ct));
        rows.Broken = false;
        rows.Nonfinite = true;
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.QueryAsync(Actor(), Request, null, 2, Ct));
        rows.Nonfinite = false;
        rows.Oversized = true;
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.QueryAsync(Actor(), Request, null, 2, Ct));
    }

    [Fact]
    public async Task Trip_summary_uses_authoritative_facts_and_enforces_permission_and_scope()
    {
        var actor = Actor();
        var source = new Trips();
        var scope = new Scope();
        var service = new TripReportService(source, scope);
        var filter = new ReportFilter(Now, Now.AddDays(1));
        var summary = await service.GetAsync(actor, filter, Ct);
        Assert.Equal(1, summary.TotalTrips);
        Assert.Equal(10000, summary.CompletedBasisPoints);
        Assert.Equal(new Money(123, "SAR"), summary.AverageFare);
        Assert.Equal(actor.Id, source.ActorId);
        Assert.Equal(403, (await Assert.ThrowsAsync<AppFault>(() => service.GetAsync(actor with { Permissions = ["adm-01.queryReport"] }, filter, Ct))).Status);
        scope.Allowed = false;
        Assert.Equal(403, (await Assert.ThrowsAsync<AppFault>(() => service.GetAsync(actor, filter, Ct))).Status);
        Assert.Equal(1, source.Calls);
    }

    [Fact]
    public async Task Trip_summary_rejects_missing_stale_or_mismatched_source_evidence()
    {
        var actor=Actor();
        var filter=new ReportFilter(Now,Now.AddDays(1));
        foreach (var source in new Trips[]
        {
            new(){Stale=true}, new(){OutsideSelection=true}, new(){WrongSession=true},
            new(){MissingFinance=true}, new(){MissingSource=true}
        })
        {
            var service=new TripReportService(source,new Scope());
            var fault=await Assert.ThrowsAsync<AppFault>(()=>service.GetAsync(actor,filter,Ct));
            Assert.Equal(503,fault.Status);
        }
    }

    private sealed class Scope : IReportScope
    {
        public bool Allowed { get; set; } = true;
        public Action? OnRecheck { get; set; }
        private int checks;
        public Task<bool> AllowsAsync(AuthenticatedActor actor, string operation, ReportSelection selection, CancellationToken ct)
        {
            if (++checks == 2) OnRecheck?.Invoke();
            return Task.FromResult(Allowed);
        }
    }

    private sealed class Rows : IReportRows
    {
        public ReportRow[] Data { get; } = Enumerable.Range(1, 3).Select(i =>
            new ReportRow(new Guid(i, 0, 0, new byte[8]), $"Row {i}", [new Metric("count", i, "count")])).ToArray();
        public int Calls { get; private set; }
        public int LastTake { get; private set; }
        public string? LastOperation { get; private set; }
        public IReadOnlyList<ReportRow>? Override { get; set; }
        public bool Oversized { get; set; }
        public bool Broken { get; set; }
        public bool Nonfinite { get; set; }
        public Task<IReadOnlyList<ReportRow>> ReadAsync(AuthenticatedActor actor, string operation, ReportSelection selection,
            Guid? after, int take, CancellationToken ct)
        {
            Calls++;
            LastTake = take;
            LastOperation = operation;
            Assert.Equal("queryReport", operation);
            IReadOnlyList<ReportRow> result = Override ?? (Oversized ? [Data[0] with { Label = new string('x', ReportExportWorker.MaxCellChars + 1) }] : Broken ? [Data[0], Data[0]] :
                Nonfinite ? [Data[0] with { Metrics = [new Metric("bad", double.NaN, "count")] }] :
                Data.Where(x => after is null || x.Id.CompareTo(after.Value) > 0).Take(take).ToArray());
            return Task.FromResult(result);
        }
    }

    private sealed class Trips : ITripReportSource
    {
        public bool Stale {get;set;}
        public bool OutsideSelection {get;set;}
        public bool WrongSession {get;set;}
        public bool MissingFinance {get;set;}
        public bool MissingSource {get;set;}
        public Guid ActorId { get; private set; }
        public Task<bool> IsTripSnapshotCurrentAsync(AuthenticatedActor actor,OperationalReportFence fence,CancellationToken ct) =>
            Task.FromResult(!Stale && fence.ActorId==actor.Id && fence.SessionId==actor.SessionId);
        public int Calls { get; private set; }
        public Task<TripReportData?> ReadAsync(AuthenticatedActor actor, ReportSelection selection, CancellationToken ct)
        {
            Calls++;
            ActorId = actor.Id;
            if (MissingSource) return Task.FromResult<TripReportData?>(null);
            return Task.FromResult<TripReportData?>(new TripReportData([
                new(Guid.NewGuid(), OutsideSelection?selection.To:Now, "completed", null, null, null, null, null, 10, 123, "SAR")
            ], "SAR", new("getTripReport",actor.Id,WrongSession?Guid.NewGuid():actor.SessionId,selection,
                MissingFinance?[new("trips","t1")]:[new("trips","t1"),new("finance","f1")])));
        }
    }
}
