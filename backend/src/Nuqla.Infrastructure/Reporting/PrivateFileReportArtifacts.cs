using Nuqla.Application.Reporting;

namespace Nuqla.Infrastructure.Reporting;

/// <summary>Filesystem adapter for a trusted, dedicated, private root outside
/// all static-file roots. Never exposes a URL. Deployment must protect the
/// root against other writers and provision an authorized download provider.</summary>
public sealed class PrivateFileReportArtifacts : IPrivateReportArtifacts
{
    private readonly string root;
    public PrivateFileReportArtifacts(string privateRoot)
    {
        if (!Path.IsPathFullyQualified(privateRoot)) throw new ArgumentException("Absolute private root required.");
        root = Path.GetFullPath(privateRoot);
        if (!Directory.Exists(root)) throw new ArgumentException("Private root must be provisioned.");
    }

    public async Task WriteAsync(string key, ReadOnlyMemory<byte> content, CancellationToken ct)
    {
        var parts = key.Split('/');
        if (parts.Length != 3 || parts[0] != "report-exports" ||
            !Guid.TryParseExact(parts[1], "N", out var owner) || owner == Guid.Empty ||
            parts[2].Length != 36 || !Guid.TryParseExact(parts[2][..32], "N", out var id) || id == Guid.Empty ||
            parts[2][32..] is not (".csv" or ".pdf"))
            throw new ArgumentException("Invalid private artifact key.", nameof(key));
        if (content.Length > ReportExportWorker.MaxBytes) throw new ArgumentException("Artifact exceeds byte limit.");
        var folder = Path.Combine(root, parts[0], owner.ToString("N"));
        if (OperatingSystem.IsWindows()) Directory.CreateDirectory(folder);
        else Directory.CreateDirectory(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        var target = Path.Combine(folder, id.ToString("N") + parts[2][32..]);
        var temporary = Path.Combine(folder, Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write,
                Share = FileShare.None, Options = FileOptions.Asynchronous };
            if (!OperatingSystem.IsWindows()) options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            await using (var stream = new FileStream(temporary, options))
            {
                await stream.WriteAsync(content, ct);
                await stream.FlushAsync(ct);
            }
            ct.ThrowIfCancellationRequested();
            File.Move(temporary, target, overwrite: true);
        }
        finally { File.Delete(temporary); }
    }
}
