using System.Security.Claims;
using System.Text.Json;
using Nuqla.Api.Http;
using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;
using Nuqla.Infrastructure.Finance;

namespace Nuqla.Api.Finance;

public static class CaptainExpenseEndpoints
{
    public static void MapCaptainExpenses(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/expenses", async (HttpContext c, string? cursor, int? limit, CaptainExpenseService s, CancellationToken ct) =>
            Results.Ok(await s.ListAsync(Actor(c), cursor, limit ?? 25, ct))).ForOperation("listExpenses");
        app.MapPost("/api/v1/expenses", async (HttpContext c, JsonElement body, CaptainExpenseService s, CancellationToken ct) =>
            Results.Ok(await s.AddAsync(Actor(c), RequestContracts.Decode<ExpenseInput>(body), c.Request.Headers["Idempotency-Key"].ToString(), ct))).ForOperation("addExpense");
        app.MapDelete("/api/v1/expenses/{id:guid}", async (HttpContext c, Guid id, CaptainExpenseService s, CancellationToken ct) =>
        {
            await s.DeleteAsync(Actor(c), id, ct);
            return Results.NoContent();
        }).ForOperation("deleteExpense");
        app.MapGet("/api/v1/expenses/summary", async (HttpContext c, DateTimeOffset? from, DateTimeOffset? to, CaptainExpenseService s, CancellationToken ct) =>
            Results.Ok(await s.SummaryAsync(Actor(c), from, to, ct))).ForOperation("getExpenseSummary");
    }

    private static AuthenticatedActor Actor(HttpContext c) => new(c.ActorId(), Guid.Parse(c.User.FindFirstValue("sid")!), c.User.FindFirstValue(ClaimTypes.Role)!, []);
}
