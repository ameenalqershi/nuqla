using System.Security.Cryptography;
using System.Text;
using Nuqla.Application.Branding;

namespace Nuqla.Api.Promotions;

/// <summary>The page an invitation link opens: what فائد is and where to download it.</summary>
public sealed class InvitePage
{
    private const string Style = """
        body { margin: 0; min-height: 100vh; display: grid; place-items: center; background: #f0f0f2; color: #0b0b0c; font: 18px/1.7 system-ui, sans-serif }
        main { box-sizing: border-box; width: min(92vw, 420px); overflow: hidden; background: #fff; border-radius: 28px; text-align: center; box-shadow: 0 18px 50px #17171c26 }
        header { padding: 34px 28px 30px; background: radial-gradient(circle at 0 0, #ff6a04 0 46px, #ff6a0440 47px, #ff6a0400 190px), #0b0b0c }
        svg { display: block; margin: auto } section { padding: 24px 28px 28px }
        h1 { margin: 0; font-size: 26px } p { margin: 8px 0 20px }
        a { display: block; margin-top: 12px; padding: 12px; border-radius: 16px; background: #0b0b0c; color: #fff; font-weight: 600; text-decoration: none }
        """;
    private static readonly string Policy = $"default-src 'none'; style-src 'sha256-{Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(Style)))}'; base-uri 'none'; form-action 'none'; frame-ancestors 'none'";
    private readonly string _html;
    public string Android { get; private init; } = "";
    public string Apple { get; private init; } = "";
    private InvitePage(string links) => _html = $"""
        <!doctype html><html lang="ar" dir="rtl"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1">
        <meta name="robots" content="noindex"><title>دعوة إلى فائد</title><style>{Style}</style></head>
        <body><main><header>{BrandMark.Svg("#ffffff", 190)}</header><section><h1>صديقك يدعوك إلى فائد</h1><p>اطلب سيارة داخل المدينة واعرف الأجرة قبل أن تركب.</p>{links}</section></main></body></html>
        """;

    public static InvitePage Create(string? android, string? apple)
    {
        var links = Link(android, "play.google.com", "تنزيل التطبيق لهواتف أندرويد") + Link(apple, "apps.apple.com", "تنزيل التطبيق لهواتف آيفون");
        return new(links.Length > 0 ? links : "<p>سيتوفر التطبيق للتنزيل قريبًا.</p>") { Android = android?.Trim() ?? "", Apple = apple?.Trim() ?? "" };
    }

    private static string Link(string? address, string host, string label)
    {
        if (string.IsNullOrWhiteSpace(address)) return "";
        if (!Uri.TryCreate(address, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps || uri.Host != host)
            throw new InvalidOperationException($"The app download address must start with https://{host}/.");
        return $"<a href=\"{System.Net.WebUtility.HtmlEncode(uri.AbsoluteUri)}\" rel=\"noopener noreferrer\">{label}</a>";
    }

    public IResult Write(HttpContext context)
    {
        context.Response.Headers.ContentSecurityPolicy = Policy;
        context.Response.Headers["Referrer-Policy"] = "no-referrer";
        context.Response.Headers.XContentTypeOptions = "nosniff";
        return Results.Content(_html, "text/html; charset=utf-8");
    }
}
