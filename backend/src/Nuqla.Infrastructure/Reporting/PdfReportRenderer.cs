using System.Globalization;
using Nuqla.Application.Branding;
using Nuqla.Application.Reporting;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Reporting;
using QuestPDF.Drawing;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using Document = QuestPDF.Fluent.Document;

namespace Nuqla.Infrastructure.Reporting;

/// <summary>Arabic, right-to-left report pages with the font of the applications embedded.
/// It shows exactly the rows of the CSV file; nothing is calculated here.</summary>
public sealed class PdfReportRenderer : IPdfReportRenderer
{
    private const string Family = "Tajawal", Ink = BrandMark.Black, Muted = "#66666E", Line = "#E2E2E6", Brand = BrandMark.Orange;
    private const int Columns = 6;
    private static readonly TimeSpan Yemen = TimeSpan.FromHours(3);

    static PdfReportRenderer()
    {
        // Free for companies below the revenue limit of the QuestPDF community licence; see docs/KEYS.ar.md.
        QuestPDF.Settings.License = LicenseType.Community;
        QuestPDF.Settings.UseSystemFonts = false;
        var assembly = typeof(PdfReportRenderer).Assembly;
        foreach (var name in assembly.GetManifestResourceNames().Where(n => n.EndsWith(".ttf", StringComparison.Ordinal)))
            using (var font = assembly.GetManifestResourceStream(name)!) FontManager.RegisterFontFromStream(font);
    }

    public Task<ReadOnlyMemory<byte>> RenderAsync(ReportSelection selection, IReadOnlyList<ReportRow> rows, int maxBytes, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var metrics = rows.SelectMany(r => r.Metrics).Select(m => (m.Key, m.Unit)).Distinct().ToArray();
        var document = Document.Create(all => all.Page(page =>
        {
            page.Size(metrics.Length > 3 ? PageSizes.A4.Landscape() : PageSizes.A4);
            page.Margin(32); page.ContentFromRightToLeft();
            page.DefaultTextStyle(t => t.FontFamily(Family).FontSize(10).FontColor(Ink));
            page.Header().PaddingBottom(12).Column(head =>
            {
                head.Item().Row(row =>
                {
                    row.RelativeItem().AlignMiddle().Text(BrandMark.Name + " • " + Title(selection.Kind)).FontSize(18).Bold();
                    row.ConstantItem(82).Svg(BrandMark.Svg(BrandMark.Black, 82));
                });
                head.Item().Text($"من {Day(selection.From)} حتى {Day(selection.To.AddTicks(-1))} • عدد الصفوف: {rows.Count}").FontColor(Muted);
            });
            page.Content().Element(body => Body(body, rows, metrics, ct));
            page.Footer().AlignCenter().Text(t => { t.Span("صفحة "); t.CurrentPageNumber(); t.Span(" من "); t.TotalPages(); });
        }));
        var content = document.GeneratePdf();
        ct.ThrowIfCancellationRequested();
        return Task.FromResult<ReadOnlyMemory<byte>>(content.Length > maxBytes ? ReadOnlyMemory<byte>.Empty : content);
    }

    private static void Body(IContainer body, IReadOnlyList<ReportRow> rows, (string Key, string Unit)[] metrics, CancellationToken ct)
    {
        if (rows.Count == 0) { body.PaddingTop(40).AlignCenter().Text("لا توجد بيانات في هذه الفترة").FontColor(Muted); return; }
        // Many different figures do not fit side by side, so each row lists its own.
        var wide = metrics.Length <= Columns;
        body.Table(table =>
        {
            table.ColumnsDefinition(c => { c.RelativeColumn(2); if (wide) foreach (var _ in metrics) c.RelativeColumn(); else c.RelativeColumn(5); });
            table.Header(h =>
            {
                void Title(string text) => h.Cell().BorderBottom(1).BorderColor(Brand).PaddingVertical(5).PaddingHorizontal(3).Text(text).Bold();
                Title("البيان");
                if (wide) foreach (var (key, unit) in metrics) Title($"{key} ({unit})"); else Title("القيم");
            });
            foreach (var row in rows)
            {
                ct.ThrowIfCancellationRequested();
                void Cell(string text) => table.Cell().BorderBottom(0.5f).BorderColor(Line).PaddingVertical(4).PaddingHorizontal(3).Text(text);
                Cell(row.Label);
                if (wide) foreach (var m in metrics) Cell(row.Metrics.Where(x => (x.Key, x.Unit) == m).Select(x => Number(x.Value)).FirstOrDefault() ?? "—");
                else Cell(string.Join(" • ", row.Metrics.Select(x => $"{x.Key}: {Number(x.Value)} {x.Unit}")));
            }
        });
    }

    private static string Title(string kind) => kind switch
    {
        "trips" => "تقرير الرحلات", "revenue" => "تقرير الإيرادات", "captains" => "تقرير الكباتن", "riders" => "تقرير العملاء",
        "payments" => "تقرير المدفوعات", "audit" => "سجل التدقيق", _ => "تقرير",
    };
    private static string Number(double value) => value.ToString("#,0.##", CultureInfo.InvariantCulture);
    private static string Day(DateTimeOffset at) => at.ToOffset(Yemen).ToString("yyyy/MM/dd", CultureInfo.InvariantCulture);
}
