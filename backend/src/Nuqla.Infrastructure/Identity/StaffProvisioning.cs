using Microsoft.EntityFrameworkCore;
using Nuqla.Domain.Authorization;
using Nuqla.Domain.Identity;
using Nuqla.Infrastructure.Persistence;

namespace Nuqla.Infrastructure.Identity;

/// <summary>Creates the four roles of the original staff screen and makes one console
/// administrator their owner. Runs from the server command line only. Existing
/// role permissions are never overwritten.</summary>
public static class StaffProvisioning
{
    private static readonly string[] Trips=["trp-01.listTrips","trp-01.getTrip","map-01.getTripLocation","map-01.getTripRoute","trp-02.getReceipt"];
    private static readonly string[] Reports=["adm-01.getDashboard","adm-01.getReportSummary","adm-01.getAnalyticsSummary","adm-01.getDemandForecast","adm-01.getTripReport",
        "adm-01.getRevenueReport","adm-01.getCaptainReport","adm-01.getRiderReport","adm-01.getPaymentReport","adm-01.queryReport"];

    public static async Task EnsureAsync(NuqlaDbContext db,UserAccount owner,string email,IReadOnlyList<string> all,DateTimeOffset now,CancellationToken ct)
    {
        (string Name,string Description,string[] Permissions)[] defaults=
        [
            ("المدير العام","وصول إداري",[..all]),
            ("مشرف العمليات","إدارة الرحلات والأسطول",[..Trips,..Reports,"dsp-01.listDispatchRules","dsp-01.listDispatchCandidates","dsp-01.reassignTrip",
                "trp-02.quoteCancellation","trp-01.transitionTrip","map-01.getFleetSnapshot","map-01.listZones","eng-02.previewNotification","eng-02.sendNotification"]),
            ("المحاسب","الماليات والتسويات",[..Trips,..Reports,"fin-01.listSettlements","fin-01.getSettlement","fin-01.requestSettlementApproval","fin-01.decideSettlement",
                "fin-01.getFinancialDashboard","pay-02.listPayments","pay-02.getPayment","pay-02.getPaymentReceipt","pay-02.getPaymentOperationsSummary",
                "pay-02.createRefund","pay-02.listRefunds","pay-02.decideRefund","pay-02.listPaymentProviders","pay-02.getPaymentProvider",
                "fin-01.listWithdrawals","fin-01.getWithdrawal","fin-01.decideWithdrawal","fin-01.listReconciliations","fin-01.getReconciliation","fin-01.decideReconciliation","id-02.listApprovals","id-02.getApproval","id-02.decideApproval"]),
            ("موظف الدعم","التذاكر والعملاء",[..Trips,"cus-01.listRiders","cus-01.getRider","eng-02.listTickets","eng-02.getTicket",
                "eng-02.updateTicket","eng-02.addTicketMessage","eng-02.closeTicket","eng-02.getSupportSummary",
                "eng-02.createAttachmentUpload","eng-02.completeAttachmentUpload","eng-02.getAttachmentUploadState","eng-02.getAttachmentAccess",
                "saf-01.listIncidents","saf-01.getIncident","saf-01.resolveIncident","saf-01.assignIncident","saf-01.getSafetySummary"]),
        ];
        var roles=await db.Set<StaffRoleRecord>().ToListAsync(ct);
        for(var i=0;i<defaults.Length;i++)
            if(roles.All(r=>r.Position!=i))
            {
                var role=new StaffRoleRecord(Guid.NewGuid(),i,defaults[i].Name,defaults[i].Description,i==0,defaults[i].Permissions);
                roles.Add(role);db.Add(role);
            }
        var top=roles.Single(r=>r.Owner);
        // A later release may define new operations; the owner always holds them all.
        if(!top.Permissions.Order(StringComparer.Ordinal).SequenceEqual(all.Distinct().Order(StringComparer.Ordinal)))top.Update(top.Name,[..all]);
        owner.SetPermissions([..all]);
        if(!await db.Set<StaffAssignment>().AnyAsync(a=>a.ActorId==owner.Id,ct))
            db.Add(new StaffAssignment(owner.Id,top.Id,null,email,null,now));
    }
}
