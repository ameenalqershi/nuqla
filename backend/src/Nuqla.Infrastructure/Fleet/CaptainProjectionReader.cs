using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Nuqla.Application.CaptainOnboarding;
using Nuqla.Application.Fleet;
using Nuqla.Contracts.V1;
using Nuqla.Domain.CaptainOnboarding;
using Nuqla.Domain.Fleet;
using Nuqla.Domain.Identity;
using Nuqla.Infrastructure.Persistence;

namespace Nuqla.Infrastructure.Fleet;

/// <param name="Homeward">Where the captain is heading. Private: only the captain's own reads pass it on.</param>
public sealed record CaptainProjection(Captain Captain,long DutyVersion,bool VehicleEligible,HomeDestination? Homeward);

/// <summary>The single captain projection shared by the captain and control
/// reads, so both observe the same status and version. Requires the caller's
/// fleet transaction and authorization; stages the observed stamp, no commit.</summary>
public sealed class CaptainProjectionReader(NuqlaDbContext db,IFleetDutyStore duties,
    IFleetCatalogStore catalog,IFleetEligibilitySource eligibility,DocumentRequirements documents)
{
    public async Task<CaptainProjection> ObserveAsync(Guid captain,CancellationToken ct)
    {
        await duties.RequireDispatchTransactionAsync(ct);
        await catalog.FenceCategoriesAsync(ct);
        var account=await db.Set<UserAccount>().AsNoTracking().SingleAsync(a=>a.Id==captain,ct);
        var review=await db.Set<CaptainReviewRevision>().AsNoTracking().SingleOrDefaultAsync(r=>r.CaptainId==captain,ct);
        var current=await eligibility.GetAsync(captain,ct);
        var duty=(await duties.ReadAsync(captain,ct)).Snapshot;
        var vehicle=await catalog.ReadVehicleForCaptainAsync(captain,ct);
        var category=vehicle is null?null:await catalog.ReadCategoryAsync(vehicle.CategoryId,ct);
        var approved=current is {CaptainApproved:true};
        var eligible=approved&&current?.Vehicle is {Approval:VehicleApproval.Approved} verified&&verified.Id==vehicle?.Id;
        var fingerprint=Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
        {
            AccountVersion=account.Version,ReviewVersion=review?.Version??0,
            DocumentPolicyId=documents.Id,DocumentPolicyVersion=documents.Version,
            VehicleId=vehicle?.Id,VehicleVersion=vehicle?.Version,CategoryId=category?.Id,CategoryVersion=category?.Version,
            DutyVersion=duty.Version,approved,eligible
        })));
        var stamp=await db.Set<CaptainProjectionStamp>().SingleOrDefaultAsync(x=>x.CaptainId==captain,ct);
        if(stamp is null){stamp=new CaptainProjectionStamp(captain,fingerprint);db.Add(stamp);}
        else stamp.Observe(fingerprint);
        Vehicle? wireVehicle=vehicle is null?null:new(vehicle.Id,vehicle.CaptainId,vehicle.CategoryId,
            vehicle.Make,vehicle.Model,vehicle.Plate,vehicle.Color,vehicle.Seats,
            vehicle.Approval.ToString().ToLowerInvariant(),vehicle.Version,vehicle.ManufactureYear);
        return new(new Captain(captain,account.FullName,account.Phone,account.Status!="active"?"suspended":approved?"approved":"pending",
            duty.State.ToString().ToLowerInvariant(),stamp.Version,wireVehicle,
            BreakUntil:duty.BreakUntil,ResumeMode:duty.ResumeMode?.ToString().ToLowerInvariant()),duty.Version,eligible,duty.Homeward);
    }
}
