using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Nuqla.Infrastructure.Storage;

namespace Demo;

/// <summary>The private storage of a served demo, at the demo's own address: the phones upload and open files
/// there with the signed addresses the API gives them. As with a real service, an address that was changed,
/// has expired or is used for something else opens nothing.</summary>
internal sealed class DemoFiles(OutsideWorld outside) : IStartupFilter
{
    private const int MaxBytes = 20 * 1024 * 1024;

    /// <summary>NUQLA_DEMO_PUBLIC_URL, or the file the test build puts beside the program. Null when only this computer uses the demo.</summary>
    public static Uri? PublicAddress()
    {
        var beside = Path.Combine(AppContext.BaseDirectory, "PUBLIC_URL");
        var value = Environment.GetEnvironmentVariable("NUQLA_DEMO_PUBLIC_URL") ?? (File.Exists(beside) ? File.ReadAllText(beside) : null);
        if (string.IsNullOrWhiteSpace(value)) return null;
        // The apps open files and reports over HTTPS only.
        return Uri.TryCreate(value.Trim(), UriKind.Absolute, out var url) && url.Scheme == Uri.UriSchemeHttps ? url
            : throw new InvalidOperationException("The public address of the demo must start with https://.");
    }

    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
    {
        var settings = app.ApplicationServices.GetRequiredService<IConfiguration>();
        var bucket = new PathString("/" + settings["Storage:Bucket"]);
        app.Use(async (context, following) =>
        {
            if (context.Request.Path.StartsWithSegments(bucket)) await AnswerAsync(context, settings);
            else await following();
        });
        next(app);
    };

    private async Task AnswerAsync(HttpContext context, IConfiguration settings)
    {
        var (request, response) = (context.Request, context.Response);
        response.Headers.CacheControl = "private, no-store";
        response.Headers.XContentTypeOptions = "nosniff";
        if (request.Method is not ("GET" or "PUT") || !Signed(request, settings)) { response.StatusCode = StatusCodes.Status403Forbidden; return; }
        if (request.ContentLength > MaxBytes) { response.StatusCode = StatusCodes.Status413PayloadTooLarge; return; }
        using var body = new MemoryStream();
        await request.Body.CopyToAsync(body, context.RequestAborted);
        var (status, bytes, type) = outside.Store(request.Method, request.Path.Value!, request.QueryString.Value!, body.ToArray(),
            request.ContentType ?? "", request.Headers["x-amz-checksum-sha256"]);
        response.StatusCode = (int)status;
        if (type.Length > 0) response.ContentType = type;
        await response.Body.WriteAsync(bytes, context.RequestAborted);
    }

    /// <summary>Signs the same request again and expects the same address.</summary>
    private static bool Signed(HttpRequest request, IConfiguration settings)
    {
        string Query(string name) => request.Query[name].ToString();
        if (!DateTimeOffset.TryParseExact(Query("X-Amz-Date"), "yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal, out var at) ||
            !long.TryParse(Query("X-Amz-Expires"), NumberStyles.None, CultureInfo.InvariantCulture, out var seconds) || seconds is < 1 or > 604800 ||
            at.AddSeconds(seconds) < DateTimeOffset.UtcNow) return false;
        var headers = Query("X-Amz-SignedHeaders").Split(';').Where(name => name != "host").Distinct()
            .ToDictionary(name => name, name => request.Headers[name].ToString());
        var expected = AwsSignatureV4.Presign(request.Method, new Uri(new Uri(settings["Storage:Endpoint"]!), request.Path.Value), settings["Storage:Region"]!,
            settings["Storage:AccessKeyId"]!, settings["Storage:SecretAccessKey"]!, at, TimeSpan.FromSeconds(seconds), headers);
        var signature = QueryHelpers.ParseQuery(expected.Query)["X-Amz-Signature"].ToString();
        return CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(signature), Encoding.UTF8.GetBytes(Query("X-Amz-Signature")));
    }
}
