using Nuqla.Contracts.V1;
using Nuqla.Domain.Reporting;
using Nuqla.Infrastructure.Reporting;

namespace Nuqla.IntegrationTests.Reporting;

public sealed class PdfReportRendererTests
{
    private static readonly ReportSelection Week = new("revenue", new(2026, 12, 10, 21, 0, 0, TimeSpan.Zero), new(2026, 12, 17, 21, 0, 0, TimeSpan.Zero));
    private static ReportRow[] Rows(int count, int metrics) => [.. Enumerable.Range(1, count).Select(i =>
        new ReportRow(Guid.NewGuid(), $"رحلة رقم NQ-{i:0000}", [.. Enumerable.Range(1, metrics).Select(m => new Metric($"قيمة {m}", i * m * 1250.5, "ر.ي"))]))];

    [Theory]
    [InlineData(0, 0)]
    [InlineData(3, 2)]
    [InlineData(120, 5)]
    [InlineData(40, 12)]
    public async Task WritesACompleteArabicFile(int count, int metrics)
    {
        var file = await new PdfReportRenderer().RenderAsync(Week, Rows(count, metrics), 8 * 1024 * 1024, default);
        Assert.True(file.Span.StartsWith("%PDF-"u8)); Assert.True(file.Span[^32..].IndexOf("%%EOF"u8) >= 0);
        if (Environment.GetEnvironmentVariable("NUQLA_PDF_SAMPLES") is { } folder) await File.WriteAllBytesAsync(Path.Combine(folder, $"{count}-{metrics}.pdf"), file.ToArray());
    }

    [Fact]
    public async Task AFileOverTheLimitIsNotReturned() =>
        Assert.True((await new PdfReportRenderer().RenderAsync(Week, Rows(5, 2), 100, default)).IsEmpty);
}
