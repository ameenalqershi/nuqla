using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Common;
using Nuqla.Application.Finance;
using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Authorization;
using Nuqla.Domain.Finance;
using Nuqla.Infrastructure.Authorization;
using Nuqla.Infrastructure.Payments;
using Nuqla.Infrastructure.Persistence;

namespace Nuqla.Infrastructure.Finance;

/// <summary>Independent approval of a frozen cash reconciliation, not
/// collection or payout. Every replay rechecks live scoped authorization.
/// No external reference supplied by a user can mark a settlement paid.</summary>
public sealed class CashSettlementApprovalService(NuqlaDbContext db,TimeProvider clock,
    CashSettlementPolicy policy,TimeSpan proposalLifetime)
{
    public async Task<Approval> RequestAsync(AuthenticatedActor actor,Guid settlementId,long version,
        string key,SettlementDecision request,CancellationToken ct)
    {
        Validate(actor,settlementId,key);
        if(version!=1)throw AppFault.Version();
        if(request.Decision!="approve"||request.ReasonCode is not null||request.ExternalReference is not null||
            request.PayoutMethodId is not null)throw AppFault.Invalid("طلب اعتماد المطابقة فقط مدعوم");
        policy.Validate();
        if(proposalLifetime<TimeSpan.FromMinutes(1)||proposalLifetime>TimeSpan.FromDays(7))
            throw new InvalidOperationException("Explicit approval lifetime required.");
        var hash=Hash(key);
        await using var tx=await new EfUnitOfWork(db).BeginAsync(PaymentService.LockKey,ct);
        await Fence(ct);
        await Grant(actor,"fin-01.requestSettlementApproval","settlement",settlementId,ct);
        var draft=await db.Set<CashSettlementDraft>().AsNoTracking().SingleOrDefaultAsync(d=>d.Id==settlementId,ct)
            ??throw AppFault.Missing();
        if(draft.PolicyId!=policy.Id||draft.PolicyVersion!=policy.Version)throw Conflict();
        var digest=Digest(draft,actor.Id);
        var prior=await db.Set<CashSettlementApproval>().AsNoTracking().SingleOrDefaultAsync(p=>
            p.RequesterId==actor.Id&&p.RequestKeyHash==hash,ct);
        if(prior is not null)
        {
            if(prior.SettlementId!=settlementId||prior.CommandDigest!=digest)throw Conflict("idempotency_conflict");
            return await Project(prior,ct);
        }
        var current=await new CashSettlementDraftService(db,clock,policy).ProjectAsync(draft,ct);
        if(current.Version!=version)throw AppFault.Version();
        var now=Now();
        if(await db.Set<CashSettlementApproval>().AnyAsync(p=>p.SettlementId==settlementId&&p.ExpiresAt>now&&
            !db.Set<CashSettlementApprovalDecision>().Any(d=>d.ApprovalId==p.Id),ct))throw Conflict();
        var proposal=new CashSettlementApproval(draft,actor.Id,hash,digest,now,proposalLifetime);
        db.Add(proposal);
        await Grant(actor,"fin-01.requestSettlementApproval","settlement",settlementId,ct);
        await tx.CommitAsync(ct);
        return Wire(proposal,null);
    }

    public async Task<Approval> DecideAsync(AuthenticatedActor actor,Guid approvalId,long version,string key,
        ApprovalConfirmation request,CancellationToken ct)
    {
        Validate(actor,approvalId,key);
        if(version!=1)throw AppFault.Version();
        if(request.Decision is not ("approve" or "reject")||!CashSettlementApproval.IsHash(request.CommandDigest)||
            request.ReasonCode is not null||request.Notes is not null)
            throw AppFault.Invalid("قرار اعتماد غير صالح");
        var hash=Hash(key);
        await using var tx=await new EfUnitOfWork(db).BeginAsync(PaymentService.LockKey,ct);
        await Fence(ct);
        await Grant(actor,"id-02.decideApproval","approval",approvalId,ct);
        var proposal=await db.Set<CashSettlementApproval>().AsNoTracking().SingleOrDefaultAsync(p=>p.Id==approvalId,ct)
            ??throw AppFault.Missing();
        if(proposal.RequesterId==actor.Id)throw new AppFault(403,"self_approval_forbidden","يجب أن يعتمد الطلب مسؤول مستقل");
        if(request.CommandDigest!=proposal.CommandDigest)throw Conflict("command_digest_mismatch");
        var prior=await db.Set<CashSettlementApprovalDecision>().AsNoTracking().SingleOrDefaultAsync(d=>
            d.ReviewerId==actor.Id&&d.DecisionKeyHash==hash,ct);
        if(prior is not null)
        {
            if(prior.ApprovalId!=approvalId||prior.Approved!=(request.Decision=="approve")||
                prior.CommandDigest!=request.CommandDigest)throw Conflict("idempotency_conflict");
            return Wire(proposal,prior);
        }
        if(await db.Set<CashSettlementApprovalDecision>().AnyAsync(d=>d.ApprovalId==approvalId,ct))
            throw Conflict("approval_already_decided");
        if(Now()>=proposal.ExpiresAt)throw Conflict("approval_expired");
        var draft=await db.Set<CashSettlementDraft>().AsNoTracking().SingleAsync(d=>d.Id==proposal.SettlementId,ct);
        if(draft.PolicyId!=policy.Id||draft.PolicyVersion!=policy.Version||Digest(draft,proposal.RequesterId)!=proposal.CommandDigest)
            throw Conflict("command_digest_mismatch");
        var settlement=await new CashSettlementDraftService(db,clock,policy).ProjectAsync(draft,ct);
        if(settlement.Version!=proposal.ResourceVersion)throw AppFault.Version();
        await Grant(actor,"id-02.decideApproval","approval",approvalId,ct);
        var now=Now();
        if(now>=proposal.ExpiresAt)throw Conflict("approval_expired");
        var decision=new CashSettlementApprovalDecision(proposal,actor.Id,request.Decision=="approve",hash,
            request.CommandDigest,now);
        db.Add(decision);
        db.Add(new AuditEntry(actor.Id,decision.Approved?"settlement.approve":"settlement.reject","settlement",draft.Id,null,
            "NU-A-"+proposal.Id.ToString("N")[..8].ToUpperInvariant(),now));
        if(decision.Approved)await new SettlementNotice(db).ApprovedAsync(draft,now,ct);
        await tx.CommitAsync(ct);
        return Wire(proposal,decision);
    }

    public async Task<Approval> GetAsync(AuthenticatedActor actor,Guid approvalId,CancellationToken ct)
    {
        Validate(actor,approvalId,"read-only-scope-key");
        await using var tx=await new EfUnitOfWork(db).BeginAsync(PaymentService.LockKey,ct);
        await Fence(ct);
        await Grant(actor,"id-02.getApproval","approval",approvalId,ct);
        var proposal=await db.Set<CashSettlementApproval>().AsNoTracking().SingleOrDefaultAsync(p=>p.Id==approvalId,ct)
            ??throw AppFault.Missing();
        var result=await Project(proposal,ct);
        await Grant(actor,"id-02.getApproval","approval",approvalId,ct);
        return result;
    }

    public async Task<ApprovalPage> ListAsync(AuthenticatedActor actor,string? cursor,int limit,CancellationToken ct)
    {
        Validate(actor,actor.Id,"read-only-scope-key");
        var after=ScopedCashFinanceRead.Cursor(cursor,limit);
        await using var tx=await new EfUnitOfWork(db).BeginAsync(PaymentService.LockKey,ct);
        await Fence(ct);
        const string permission="id-02.listApprovals";
        var session=await ScopedCashFinanceRead.SessionAsync(db,clock,actor,permission,ct);
        var grants=ScopedCashFinanceRead.Grants(db,actor,permission,"approval",clock.GetUtcNow());
        var query=db.Set<CashSettlementApproval>().AsNoTracking().Where(p=>grants.Contains(p.Id));
        if(after is {} previous&&!await query.AnyAsync(p=>p.Id==previous,ct))
            throw AppFault.Invalid("مؤشر الصفحة غير صالح");
        var page=await query.Where(p=>after==null||p.Id.CompareTo(after.Value)>0)
            .OrderBy(p=>p.Id).Take(limit+1).ToListAsync(ct);
        if(after is {} id)await Grant(actor,permission,"approval",id,ct);
        foreach(var p in page)await Grant(actor,permission,"approval",p.Id,ct);
        var items=new List<Approval>();
        foreach(var p in page.Take(limit))items.Add(await Project(p,ct));
        ScopedCashFinanceRead.Check(clock,session);
        return new(items,page.Count>limit?page[limit-1].Id.ToString("N"):null);
    }

    private async Task<Approval> Project(CashSettlementApproval proposal,CancellationToken ct)=>
        Wire(proposal,await db.Set<CashSettlementApprovalDecision>().AsNoTracking()
            .SingleOrDefaultAsync(d=>d.ApprovalId==proposal.Id,ct));
    internal static Approval Wire(CashSettlementApproval p,CashSettlementApprovalDecision? d)=>
        new(p.Id,"cashSettlementReconciliation",p.SettlementId,p.RequesterId,
            d is null?"pending":d.Approved?"approved":"rejected",d is null?1:2,p.CommandDigest,p.ExpiresAt,
            p.ResourceVersion,"NU-A-"+p.Id.ToString("N"),new(p.CommissionMinor,"YER"));
    private async Task Grant(AuthenticatedActor actor,string permission,string kind,Guid id,CancellationToken ct)=>
        _=await new PostgresResourceAuthorization(db,clock).RequireAsync(actor,permission,kind,id,ct);
    private Task Fence(CancellationToken ct)=>db.Database.ExecuteSqlInterpolatedAsync(
        $"SELECT pg_advisory_xact_lock(hashtextextended({FinanceService.LockKey},0))",ct);
    private void Validate(AuthenticatedActor actor,Guid id,string key)
    {
        if(actor.Role!="control"||actor.Id==Guid.Empty||actor.SessionId==Guid.Empty)throw AppFault.Forbidden();
        if(id==Guid.Empty||key is null||!Regex.IsMatch(key,@"\A[!-~]{16,128}\z"))throw AppFault.Invalid("بيانات الاعتماد غير صالحة");
        if(db.Database.CurrentTransaction is not null||db.ChangeTracker.HasChanges())throw new InvalidOperationException("Approval requires clean scope.");
        db.ChangeTracker.Clear();
    }
    private DateTimeOffset Now(){var ticks=clock.GetUtcNow().UtcTicks;return new(ticks-ticks%10,TimeSpan.Zero);}
    private static string Hash(string value)=>Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
    private static string Digest(CashSettlementDraft d,Guid requester)=>Hash(JsonSerializer.Serialize(new
    {
        action="approveCashReconciliation.v1",settlementId=d.Id,requester,resourceVersion=1,
        d.CaptainId,d.PolicyId,d.PolicyVersion,d.PeriodFrom,d.PeriodTo,d.GrossMinor,d.CommissionMinor,d.NetMinor,d.TripCount
    })+(d.DiscountMinor==0?"":"|discount:"+d.DiscountMinor.ToString(System.Globalization.CultureInfo.InvariantCulture))
        +(d.BonusMinor==0?"":"|bonus:"+d.BonusMinor.ToString(System.Globalization.CultureInfo.InvariantCulture)));
    private static AppFault Conflict(string code="state_conflict")=>new(409,code,"طلب الاعتماد أو أدلة المطابقة غير متطابقة");
}
