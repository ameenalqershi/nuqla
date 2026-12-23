using System.Collections.Concurrent;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Npgsql;
using QuestPDF.Drawing;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace Demo;

/// <summary>Readable papers for the invented people of the demo, drawn from their own records when someone opens
/// the file. Every paper says that it is a specimen and copies no real document. Only the generated cards of the
/// demo are replaced: a picture that a phone uploaded is shown as it is.</summary>
internal sealed partial class DemoPapers(NpgsqlDataSource data)
{
    private const string Ink = "#071A38", Muted = "#5B6B80", Teal = "#006E75", Pale = "#E9F3F4";
    private static readonly TimeSpan Yemen = TimeSpan.FromHours(3);
    private readonly ConcurrentDictionary<Guid, byte[]?> drawn = new();

    private sealed record Paper(string Kind, string Owner, string City, int Seed, DateTime Sent, DateTime? Expires, string? Refusal,
        string? Make, string? Model, string? Plate, string? Color, int? Year, string? Subject);

    static DemoPapers()
    {
        QuestPDF.Settings.License = LicenseType.Community;
        QuestPDF.Settings.UseSystemFonts = false;
        var assembly = typeof(Nuqla.Infrastructure.Reporting.PdfReportRenderer).Assembly;
        foreach (var name in assembly.GetManifestResourceNames().Where(n => n.EndsWith(".ttf", StringComparison.Ordinal)))
            using (var font = assembly.GetManifestResourceStream(name)!) FontManager.RegisterFontFromStream(font);
    }

    /// <summary>The paper behind a stored file, or null when the file itself must be shown.</summary>
    public byte[]? Picture(string key)
    {
        var at = VerifiedFile().Match(key);
        return at.Success ? drawn.GetOrAdd(Guid.ParseExact(at.Groups[1].Value, "N"), id => Find(id) is { } paper ? Draw(paper) : null) : null;
    }

    private Paper? Find(Guid file)
    {
        using var command = data.CreateCommand("""
            SELECT a."FileName", a."Sha256", a."CreatedAt", p."FullName", d."Kind", d."ExpiresAt", d."Reason",
                   v."Make", v."Model", v."Plate", v."Color", v."ManufactureYear", t."Subject", r."CityId"
            FROM support.ticket_attachments a
            JOIN identity.accounts p ON p."Id" = a."OwnerId"
            LEFT JOIN captain_onboarding.document_reviews d ON d."VerifiedFileId" = a."Id"
            LEFT JOIN captain_onboarding.registrations r ON r."CaptainId" = d."CaptainId"
            LEFT JOIN fleet.vehicles v ON v."Id" = d."VehicleId"
            LEFT JOIN support.tickets t ON t."Id" = a."TicketId"
            WHERE a."Id" = $1
            """);
        command.Parameters.Add(new() { Value = file });
        using var row = command.ExecuteReader();
        if (!row.Read()) return null;
        string? Text(int i) => row.IsDBNull(i) ? null : row.GetString(i);
        var number = GeneratedCard().Match(row.GetString(0));
        if (!number.Success || !int.TryParse(number.Groups[1].Value, CultureInfo.InvariantCulture, out var seed) ||
            Convert.ToHexStringLower(SHA256.HashData(DemoPicture.Png(seed))) != row.GetString(1)) return null;
        var kind = Text(4) ?? (Text(12) is null ? null : "ticket");
        if (kind is null) return null;
        var city = row.IsDBNull(13) ? null : DemoWorld.Cities.FirstOrDefault(c => c.Id == row.GetGuid(13))?.Name;
        return new(kind, row.GetString(3), city ?? DemoWorld.Cities[0].Name, seed, row.GetDateTime(2), row.IsDBNull(5) ? null : row.GetDateTime(5), Text(6),
            Text(7), Text(8), Text(9), Text(10), row.IsDBNull(11) ? null : row.GetInt32(11), Text(12));
    }

    private static byte[] Draw(Paper p)
    {
        // The refused papers show why they were refused.
        var owner = p.Refusal == "data_mismatch" ? DemoWorld.Person(p.Seed + 431) : p.Owner;
        var n = p.Seed / 10; // the captain's number in the story, as in the national number they typed
        var issued = (p.Expires ?? p.Sent).AddYears(p.Kind == "vehicle_insurance" ? -1 : -10);
        if (issued > p.Sent) issued = p.Sent.AddDays(-20); // nobody sends a paper before it is issued
        var expires = p.Expires is { } end ? Day(end) : "—";
        var (title, portrait, lines) = p.Kind switch
        {
            "national_id" => ("بطاقة شخصية", true, new[]
            {
                ("الاسم", owner), ("الرقم الوطني", $"010{n:00000000}"), ("تاريخ الميلاد", Day(new DateTime(1978 + n * 7 % 24, 1 + n % 12, 1 + n * 5 % 28))),
                ("محل الميلاد", p.City), ("تاريخ الإصدار", Day(issued)), ("تاريخ الانتهاء", expires),
            }),
            "driving_license" => ("رخصة قيادة", true,
            [
                ("الاسم", owner), ("رقم الرخصة", $"DL-{200000 + n * 7919 % 799999}"), ("الفئة", "خصوصي"),
                ("جهة الإصدار", "مرور " + p.City), ("تاريخ الإصدار", Day(issued)), ("تاريخ الانتهاء", expires),
            ]),
            "vehicle_registration" => ("استمارة مركبة", false,
            [
                ("المالك", owner), ("رقم اللوحة", p.Plate ?? "—"), ("الصنع والطراز", $"{p.Make} {p.Model}"), ("سنة الصنع", $"{p.Year}"),
                ("اللون", p.Color ?? "—"), ("رقم الهيكل", $"DEMO{p.Year}{n * 104729 % 9999999:0000000}"), ("تاريخ الانتهاء", expires),
            ]),
            "vehicle_insurance" => ("وثيقة تأمين مركبة", false,
            [
                ("المؤمَّن له", owner), ("رقم الوثيقة", $"INS-{300000 + n * 6151 % 699999}"), ("المركبة", $"{p.Make} {p.Model} {p.Year}"), ("رقم اللوحة", p.Plate ?? "—"),
                ("نوع التغطية", "المسؤولية تجاه الغير"), ("بداية التأمين", Day(issued)), ("نهاية التأمين", expires),
            ]),
            _ => ("صورة مرفقة بالبلاغ", false, new[] { ("مقدم البلاغ", owner), ("الموضوع", p.Subject ?? "—"), ("تاريخ الإرسال", Day(p.Sent)) }),
        };
        var card = Document.Create(all => all.Page(page =>
        {
            page.Size(500, 330); page.ContentFromRightToLeft(); page.PageColor(Colors.White);
            page.DefaultTextStyle(t => t.FontFamily("Tajawal").FontSize(16).FontColor(Ink));
            page.Header().Background(Teal).PaddingHorizontal(20).PaddingVertical(10).Row(head =>
            {
                head.RelativeItem().Text(title).FontSize(21).Bold().FontColor(Colors.White);
                head.AutoItem().AlignMiddle().Text("نموذج تجريبي").FontSize(13).FontColor(Colors.White);
            });
            page.Content().Background(Pale).Padding(18).Row(body =>
            {
                body.Spacing(18);
                body.RelativeItem().Column(rows =>
                {
                    rows.Spacing(lines.Length > 6 ? 9 : 12);
                    foreach (var (name, value) in lines)
                        rows.Item().Row(row =>
                        {
                            row.ConstantItem(112).Text(name).FontSize(15).FontColor(Muted);
                            row.RelativeItem().Text(value).Bold();
                        });
                });
                if (portrait) body.ConstantItem(112).Height(142).Svg(Portrait(p.Seed));
            });
            page.Footer().Background(Colors.White).PaddingVertical(8).AlignCenter()
                .Text("بيانات مُختلَقة لتجربة تطبيق نقلة، وليست وثيقة رسمية").FontSize(11).FontColor(Muted);
        }));
        return card.GenerateImages(new ImageGenerationSettings
        { ImageFormat = ImageFormat.Png, RasterDpi = p.Refusal == "unclear_photo" ? 24 : 190 }).Single();
    }

    /// <summary>A figure without a face: nobody is pictured here.</summary>
    private static string Portrait(int seed)
    {
        var shirt = new[] { "#3B6E8F", "#6B7F5E", "#8A6B4E", "#4F5D75" }[seed / 10 % 4];
        return $"""
            <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 112 142">
              <rect width="112" height="142" rx="6" fill="#C9DADD"/>
              <path d="M10 142 C10 104 34 94 56 94 C78 94 102 104 102 142 Z" fill="{shirt}"/>
              <rect x="46" y="76" width="20" height="24" fill="#C79A76"/>
              <ellipse cx="56" cy="58" rx="22" ry="27" fill="#D6AA86"/>
              <path d="M33 56 C31 26 81 26 79 56 C75 44 66 40 56 40 C46 40 37 44 33 56 Z" fill="#33261E"/>
            </svg>
            """;
    }

    private static string Day(DateTime at) => (at.Kind == DateTimeKind.Utc ? at + Yemen : at).ToString("yyyy/MM/dd", CultureInfo.InvariantCulture);

    [GeneratedRegex("/verified/([0-9a-f]{32})/")]
    private static partial Regex VerifiedFile();
    [GeneratedRegex(@"^photo-(\d+)\.png$")]
    private static partial Regex GeneratedCard();
}
