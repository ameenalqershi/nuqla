using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Domain.Reporting;

namespace Nuqla.Application.Reporting;

/// <summary>Opaque authoritative revision or evidence digest, including any resource
/// authorization revisions. Never a client-provided identifier or permission grant.</summary>
public sealed record OperationalSourceEvidence(string Source, string Revision);
public sealed record OperationalReportSnapshot<T>(T Facts, OperationalReportFence Fence) where T : class;

/// <summary>Bind every source to the same full selection, actor and session. Null
/// filters retain their authorized-scope meaning; adapters must not silently narrow
/// the cohort or fill missing modules with zeros. Support evidence covers the
/// explicitly approved complaint cohort, not open-ticket or free-text counts.</summary>
public sealed record OperationalReportFence(string Operation, Guid ActorId, Guid SessionId,
    ReportSelection Selection, IReadOnlyList<OperationalSourceEvidence> Sources)
{
    public OperationalReportFence Validate(AuthenticatedActor actor, string operation, ReportSelection selection)
    {
        string[] required = operation switch
        {
            "getRevenueReport" or "getPaymentReport" => ["finance"],
            "getTripReport" => ["finance", "trips"],
            "getCaptainReport" => ["dispatch", "duty", "ratings"],
            "getRiderReport" => ["identity", "support", "trips"],
            _ => throw Unavailable()
        };
        if (Operation != operation || ActorId != actor.Id || SessionId != actor.SessionId ||
            actor.Id == Guid.Empty || actor.SessionId == Guid.Empty || Selection != selection ||
            Sources is null || Sources.Count != required.Length)
            throw Unavailable();
        var evidence = Sources.ToArray();
        if (evidence.Any(x => x is null || string.IsNullOrWhiteSpace(x.Revision) ||
            x.Revision.Length > 256 || x.Revision.Any(char.IsControl)) ||
            !evidence.Select(x => x.Source).OrderBy(x => x, StringComparer.Ordinal).SequenceEqual(required))
            throw Unavailable();
        return this with
        {
            Sources = Array.AsReadOnly(evidence.OrderBy(x => x.Source, StringComparer.Ordinal).ToArray())
        };
    }

    private static AppFault Unavailable() => new(503, "report_source_unavailable", "إصدار بيانات التقرير غير مكتمل");
}
