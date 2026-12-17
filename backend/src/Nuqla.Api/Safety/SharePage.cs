using System.Security.Cryptography;
using System.Text;

namespace Nuqla.Api.Safety;

/// <summary>The page a shared link opens. It is one fixed document: the token stays in
/// the browser after the # sign and is sent only to this server's shared-trip read.</summary>
internal static class SharePage
{
    private const string Script = """
        const $ = id => document.getElementById(id), token = location.hash.slice(1);
        const names = { assigned: 'تم تعيين الكابتن', arriving: 'الكابتن في الطريق إلى الراكب', arrived: 'وصل الكابتن إلى الراكب',
          inProgress: 'الرحلة جارية', completed: 'انتهت الرحلة', cancelled: 'أُلغيت الرحلة', noShow: 'أُغلقت الرحلة' };
        const ended = ['completed', 'cancelled', 'noShow'];
        let timer;
        function show(state, note, map) {
          $('state').textContent = state; $('note').textContent = note;
          $('map').hidden = !map; if (map) $('map').href = 'https://www.google.com/maps?q=' + map.latitude + ',' + map.longitude;
        }
        async function read() {
          clearTimeout(timer);
          if (!/^[0-9A-F]{64}$/.test(token)) return show('الرابط غير صحيح', 'اطلب من صاحب الرحلة إرسال الرابط مرة أخرى.');
          try {
            const reply = await fetch('/api/v1/shared-trip?token=' + token, { cache: 'no-store', referrerPolicy: 'no-referrer' });
            if (reply.status === 410) return show('انتهت المشاركة', 'انتهت مدة الرابط أو أوقفه صاحب الرحلة.');
            if (reply.status === 409) show('نبحث عن كابتن آخر', 'تتحدث الصفحة تلقائيًا.');
            else if (!reply.ok) throw 0;
            else {
              const trip = await reply.json(), done = ended.includes(trip.status);
              show(names[trip.status] || 'الرحلة جارية', done ? '' : trip.location ? 'آخر تحديث ' + new Date().toLocaleTimeString('ar') : 'موقع السيارة غير متاح الآن.', trip.location);
              if (done) return;
            }
          } catch { show('تعذر تحديث الرحلة', 'تحقق من الاتصال بالإنترنت. نعيد المحاولة تلقائيًا.'); }
          timer = setTimeout(read, 15000);
        }
        addEventListener('hashchange', () => location.reload());
        read();
        """;
    private const string Style = """
        body { margin: 0; min-height: 100vh; display: grid; place-items: center; background: #f5f6f8; color: #14213d; font: 18px/1.7 system-ui, sans-serif }
        main { box-sizing: border-box; width: min(92vw, 420px); padding: 28px; background: #fff; border-radius: 18px; text-align: center }
        h1 { margin: 0 0 4px; font-size: 18px; font-weight: 600 } #state { margin: 12px 0 0; font-size: 26px; font-weight: 700 } #note { margin: 4px 0 20px }
        a { display: block; padding: 12px; border-radius: 12px; background: #14213d; color: #fff; text-decoration: none } a[hidden] { display: none }
        """;
    private static readonly string Html = $"""
        <!doctype html><html lang="ar" dir="rtl"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1">
        <meta name="robots" content="noindex"><title>متابعة رحلة • نقلة</title><style>{Style}</style></head>
        <body><main><h1>متابعة رحلة على نقلة</h1><p id="state" role="status">جارٍ التحميل</p><p id="note"></p>
        <a id="map" target="_blank" rel="noopener noreferrer" hidden>عرض الموقع على الخريطة</a></main><script>{Script}</script></body></html>
        """;
    private static readonly string Policy = $"default-src 'none'; connect-src 'self'; script-src '{Hash(Script)}'; style-src '{Hash(Style)}'; base-uri 'none'; form-action 'none'; frame-ancestors 'none'";

    public static IResult Write(HttpContext context)
    {
        context.Response.Headers.CacheControl = "no-store";
        context.Response.Headers.ContentSecurityPolicy = Policy;
        context.Response.Headers["Referrer-Policy"] = "no-referrer";
        context.Response.Headers.XContentTypeOptions = "nosniff";
        return Results.Content(Html, "text/html; charset=utf-8");
    }

    private static string Hash(string text) => "sha256-" + Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
}
