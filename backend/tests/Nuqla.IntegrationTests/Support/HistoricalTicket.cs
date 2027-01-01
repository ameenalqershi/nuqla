using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Nuqla.Domain.Support;
using Nuqla.Infrastructure.Persistence;

namespace Nuqla.IntegrationTests.Support;

/// <summary>Writes a ticket in the shape it had before its last change was kept (#202), for tests that start from an older schema.</summary>
internal static class HistoricalTicket
{
    public static Task InsertAsync(NuqlaDbContext db, SupportTicket t) =>
        db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO support.tickets ("Id","RequesterId","RequesterRole","Subject","Category","CreatedAt","Status","AssignedStaffId","ClosedAt","ClosureReason","Version",messages)
            VALUES ({t.Id},{t.RequesterId},{t.RequesterRole.ToString()},{t.Subject},{t.Category},{t.CreatedAt},{t.Status.ToString()},{t.AssignedStaffId},{t.ClosedAt},{t.ClosureReason},{t.Version},{JsonSerializer.Serialize(t.Messages)}::jsonb)
            """);
}
