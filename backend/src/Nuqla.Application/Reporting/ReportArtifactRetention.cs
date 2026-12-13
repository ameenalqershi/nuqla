using Nuqla.Domain.Reporting;

namespace Nuqla.Application.Reporting;

public interface IExpiredReportArtifacts
{
    // Return only expired, ready, not-yet-cleaned exports, ordered by expiry then ID.
    Task<IReadOnlyList<ReportExport>> ReadExpiredAsync(DateTimeOffset cutoff, int take, CancellationToken ct);
    // Conditional, idempotent update; no mutation of the original expiry or owner.
    Task<bool> MarkDeletedAsync(Guid id, DateTimeOffset cutoff, CancellationToken ct);
}

public interface IPrivateReportArtifactDeletion
{
    // Idempotent delete at a validated, deterministic private key; missing is success.
    Task DeleteAsync(string key, CancellationToken ct);
}

public sealed class ReportArtifactRetention(IExpiredReportArtifacts repository,
    IPrivateReportArtifactDeletion artifacts, TimeProvider clock)
{
    public async Task<int> SweepAsync(int batchSize, CancellationToken ct)
    {
        if (batchSize is < 1 or > 100) throw new ArgumentOutOfRangeException(nameof(batchSize));
        var cutoff = clock.GetUtcNow().ToUniversalTime();
        cutoff = cutoff.AddTicks(-(cutoff.Ticks % 10));
        var candidates = await repository.ReadExpiredAsync(cutoff, batchSize, ct);
        if (candidates.Count > batchSize || candidates.Select(x => x.Id).Distinct().Count() != candidates.Count)
            throw new InvalidOperationException("Invalid retention batch.");

        // Validate the complete batch before deleting anything.
        foreach (var export in candidates)
        {
            if (export.Id == Guid.Empty || export.OwnerId == Guid.Empty || export.Format is not ("csv" or "pdf") ||
                export.Status != ReportExportStatus.Ready || export.ExpiresAt is not { } expiry ||
                expiry > cutoff || export.ArtifactDeletedAt is not null ||
                export.ArtifactKey != $"report-exports/{export.OwnerId:N}/{export.Id:N}.{export.Format}")
                throw new InvalidOperationException("Invalid retention candidate.");
        }

        var count = 0;
        foreach (var export in candidates)
        {
            ct.ThrowIfCancellationRequested();
            // Never mark the artifact deleted before the deletion succeeds.
            // A crash between delete and mark is safe: the next attempt is idempotent.
            await artifacts.DeleteAsync(export.ArtifactKey!, ct);
            if (await repository.MarkDeletedAsync(export.Id, cutoff, ct)) count++;
        }
        return count;
    }
}
