using Nuqla.Application.Reporting;

namespace Nuqla.Infrastructure.Reporting;

/// <summary>Filesystem adapter for a trusted, dedicated, private root outside
/// all static-file roots. Never exposes a URL. Deployment must protect the
/// root against other writers and provision an authorized download provider.</summary>
public sealed class PrivateFileReportArtifacts : IPrivateReportArtifacts, IPrivateReportArtifactReader, IPrivateReportArtifactDeletion
{
    private readonly string root;
    public PrivateFileReportArtifacts(string privateRoot)
    {
        if (!Path.IsPathFullyQualified(privateRoot)) throw new ArgumentException("Absolute private root required.");
        root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(privateRoot));
        if (!Directory.Exists(root)) throw new ArgumentException("Private root must be provisioned.");
        RejectLinks(root);
    }

    public async Task WriteAsync(string key, ReadOnlyMemory<byte> content, CancellationToken ct)
    {
        var target = Resolve(key);
        if (content.Length > ReportExportWorker.MaxBytes) throw new ArgumentException("Artifact exceeds byte limit.");
        var folder = Path.GetDirectoryName(target)!;
        RejectLinks(Path.Combine(root, "report-exports"));
        RejectLinks(folder);
        if (OperatingSystem.IsWindows()) Directory.CreateDirectory(folder);
        else Directory.CreateDirectory(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        RejectLinks(target);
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

    public Task<Stream?> OpenAsync(string key, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var target = Resolve(key);
        RejectLinks(Path.Combine(root, "report-exports"));
        RejectLinks(Path.GetDirectoryName(target)!);
        RejectLinks(target);
        try
        {
            Stream file = new FileStream(target, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete,
                4096, FileOptions.Asynchronous | FileOptions.SequentialScan);
            if (file.Length > ReportExportWorker.MaxBytes)
            { file.Dispose(); throw new IOException("Private artifact exceeds limit."); }
            return Task.FromResult<Stream?>(file);
        }
        catch (FileNotFoundException) { return Task.FromResult<Stream?>(null); }
        catch (DirectoryNotFoundException) { return Task.FromResult<Stream?>(null); }
    }

    public Task DeleteAsync(string key, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var target = Resolve(key);
        RejectLinks(Path.Combine(root, "report-exports"));
        RejectLinks(Path.GetDirectoryName(target)!);
        RejectLinks(target);
        try { File.Delete(target); }
        catch (DirectoryNotFoundException) { } // Missing is already clean.
        return Task.CompletedTask;
    }

    private string Resolve(string key)
    {
        var parts = key.Split('/');
        if (parts.Length != 3 || parts[0] != "report-exports" ||
            !Guid.TryParseExact(parts[1], "N", out var owner) || owner == Guid.Empty ||
            parts[2].Length != 36 || !Guid.TryParseExact(parts[2][..32], "N", out var id) || id == Guid.Empty ||
            parts[2][32..] is not (".csv" or ".pdf"))
            throw new ArgumentException("Invalid private artifact key.", nameof(key));
        return Path.Combine(root, parts[0], owner.ToString("N"), id.ToString("N") + parts[2][32..]);
    }

    // This is defense in depth, not protection against a privileged concurrent local writer.
    private static void RejectLinks(string path)
    {
        if (new FileInfo(path).LinkTarget is not null || new DirectoryInfo(path).LinkTarget is not null)
            throw new IOException("Private artifact path must not contain symbolic links.");
    }
}
