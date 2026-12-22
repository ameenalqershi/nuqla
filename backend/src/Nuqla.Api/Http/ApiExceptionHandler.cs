using Microsoft.AspNetCore.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Common;
using System.Text.Json;
namespace Nuqla.Api.Http;

public sealed class ApiExceptionHandler : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext context, Exception exception, CancellationToken ct)
    {
        var fault = exception switch
        {
            AppFault app => app,
            JsonException or FormatException or ArgumentException => AppFault.Invalid("بيانات الطلب غير صحيحة"),
            DbUpdateConcurrencyException => AppFault.Version(),
            _ => null
        };
        if (fault is null) return false;
        await ApiProblems.WriteAsync(context, fault.Status, fault.Code, fault.Message, fault.RetryAfterSeconds);
        return true;
    }
}
