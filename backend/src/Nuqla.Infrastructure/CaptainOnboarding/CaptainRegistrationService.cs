using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Nuqla.Application.CaptainOnboarding;
using Nuqla.Application.Common;
using Nuqla.Application.Fleet;
using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;
using Nuqla.Domain.CaptainOnboarding;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Support;
using Nuqla.Infrastructure.Persistence;

namespace Nuqla.Infrastructure.CaptainOnboarding;

/// <summary>Owner-configured joining policy: served cities, which required document
/// kinds the identity screen fills, and the secret behind number fingerprints.</summary>
public sealed class CaptainRegistrationPolicy
{
    public CaptainRegistrationPolicy(IEnumerable<City> cities,string identityKind,string licenseKind,string? fingerprintKey,DocumentRequirements documents)
    {
        Cities=cities.OrderBy(c=>c.Id).ToArray();
        if(Cities.Count is <1 or >100||Cities.Any(c=>c.Id==Guid.Empty||string.IsNullOrWhiteSpace(c.Name)||c.Name.Length>100)||
           Cities.Select(c=>c.Id).Distinct().Count()!=Cities.Count||Cities.All(c=>!c.Enabled))
            throw new InvalidOperationException("Explicit distinct service cities required.");
        if(identityKind==licenseKind||!documents.CaptainKinds.Contains(identityKind,StringComparer.Ordinal)||
           !documents.CaptainKinds.Contains(licenseKind,StringComparer.Ordinal))
            throw new InvalidOperationException("Identity and licence kinds must be distinct required captain documents.");
        FingerprintKey=Encoding.UTF8.GetBytes(fingerprintKey??"");
        if(FingerprintKey.Length<32)throw new InvalidOperationException("Identity:NationalNumberKey needs at least 32 bytes.");
        IdentityKind=identityKind;LicenseKind=licenseKind;
    }
    private CaptainRegistrationPolicy(CaptainRegistrationPolicy configured,IReadOnlyList<City> cities)
    {
        Cities=cities;IdentityKind=configured.IdentityKind;LicenseKind=configured.LicenseKind;FingerprintKey=configured.FingerprintKey;
    }
    /// <summary>The same rules for the cities staff chose. They were checked when they were saved.</summary>
    public CaptainRegistrationPolicy Serving(IReadOnlyList<City> cities)=>new(this,cities);
    public IReadOnlyList<City> Cities {get;}
    public string IdentityKind {get;}
    public string LicenseKind {get;}
    internal byte[] FingerprintKey {get;}
}

/// <summary>A captain's own joining steps. Name and city, then identity; both stay
/// editable until a reviewer approves the captain.</summary>
public sealed class CaptainRegistrationService(NuqlaDbContext db,TimeProvider clock,IIdempotentCommand commands,
    LiveCaptainReviewAuthority authority,AuthorizedCaptainReviewParticipant documents,CaptainRegistrationPolicy policy,
    CaptainDirectoryService directory,IDataProtectionProvider protection)
{
    private const string Purpose="Nuqla.NationalNumber.v1";
    internal static string? Reveal(IDataProtectionProvider protection,string stored)
    {
        try{return protection.CreateProtector(Purpose).Unprotect(stored);}
        catch(CryptographicException){return null;}
    }

    public CityPage ListCities(string? cursor,int limit)
    {
        if(limit is <1 or >100)throw AppFault.Invalid("حد الصفحة غير صالح");
        Guid after=Guid.Empty;
        if(cursor is not null&&(!Guid.TryParseExact(cursor,"N",out after)||after==Guid.Empty))throw AppFault.Invalid("مؤشر الصفحة غير صالح");
        var rows=policy.Cities.Where(c=>c.Enabled&&c.Id.CompareTo(after)>0).Take(limit+1).ToArray();
        return new(rows.Take(limit).ToArray(),rows.Length>limit?rows[limit-1].Id.ToString("N"):null);
    }

    public async Task<Captain> RegisterAsync(AuthenticatedActor actor,CaptainRegistration request,string key,CancellationToken ct)
    {
        await RequireAsync(actor,ct);
        var name=PersonDetails.Name(request.FullName);
        if(!policy.Cities.Any(c=>c.Enabled&&c.Id==request.CityId))throw AppFault.Invalid("اختر مدينة متاحة");
        await commands.ExecuteAsync(actor.Id,"registerCaptain",key,request,FleetTransaction.LockKey,async()=>
        {
            await RequirePendingAsync(actor.Id,ct);
            var account=await db.Set<UserAccount>().SingleAsync(a=>a.Id==actor.Id,ct);
            if(account.FullName!=name)account.UpdateProfile(name,account.Email,account.EmergencyPhone);
            var record=await db.Set<CaptainRegistrationRecord>().FindAsync([actor.Id],ct);
            if(record is null)db.Add(new CaptainRegistrationRecord(actor.Id,request.CityId,clock.GetUtcNow()));
            else record.ChooseCity(request.CityId);
            return actor.Id;
        },ct);
        return await ReadAsync(actor.Id,ct);
    }

    public async Task<Captain> SubmitIdentityAsync(AuthenticatedActor actor,CaptainIdentitySubmission request,string key,CancellationToken ct)
    {
        await RequireAsync(actor,ct);
        var number=request.NationalNumber;
        if(number is null||number.Length is <8 or >14||!number.All(char.IsAsciiDigit))throw AppFault.Invalid("أدخل الرقم الوطني بالأرقام كما في البطاقة");
        if(request.IdentityUploadId==Guid.Empty||request.DrivingLicenseUploadId==Guid.Empty||request.IdentityUploadId==request.DrivingLicenseUploadId)
            throw AppFault.Invalid("أرفق صورة الهوية وصورة الرخصة");
        var limit=clock.GetUtcNow().AddYears(30);
        if(new[]{request.IdentityExpiresAt,request.DrivingLicenseExpiresAt}.Any(e=>e<=clock.GetUtcNow()||e>limit))
            throw AppFault.Invalid("أدخل تاريخ انتهاء صالحًا للهوية والرخصة");
        var uploads=new[]{request.IdentityUploadId,request.DrivingLicenseUploadId};
        if(await db.Set<SupportAttachment>().CountAsync(a=>uploads.Contains(a.Id)&&a.OwnerId==actor.Id&&a.Purpose==SupportAttachment.IdentityPurpose,ct)!=2)
            throw AppFault.Missing();
        var fingerprint=Convert.ToHexStringLower(HMACSHA256.HashData(policy.FingerprintKey,Encoding.ASCII.GetBytes(number)));
        // The replay record must never reveal the number, even as a plain hash.
        var payload=new{fingerprint,request.IdentityUploadId,request.DrivingLicenseUploadId,request.IdentityExpiresAt,request.DrivingLicenseExpiresAt};
        await commands.ExecuteAsync(actor.Id,"submitCaptainIdentity",key,payload,FleetTransaction.LockKey,async()=>
        {
            await RequirePendingAsync(actor.Id,ct);
            var record=await db.Set<CaptainRegistrationRecord>().FindAsync([actor.Id],ct)
                ??throw new AppFault(409,"state_conflict","أكمل الاسم والمدينة أولًا");
            if(await db.Set<CaptainRegistrationRecord>().AnyAsync(r=>r.NationalNumberFingerprint==fingerprint&&r.CaptainId!=actor.Id,ct))
                throw new AppFault(409,"state_conflict","تعذر قبول الرقم الوطني. تواصل مع الدعم");
            // Another server's clock may be a little ahead of this one.
            var now=clock.GetUtcNow();var last=record.IdentitySubmittedAt??record.RegisteredAt;
            record.DeclareIdentity(protection.CreateProtector(Purpose).Protect(number),fingerprint,now<last?last:now);
            await documents.StageSubmissionAsync(actor,Guid.NewGuid(),new(policy.IdentityKind,request.IdentityUploadId,request.IdentityExpiresAt),ct);
            await documents.StageSubmissionAsync(actor,Guid.NewGuid(),new(policy.LicenseKind,request.DrivingLicenseUploadId,request.DrivingLicenseExpiresAt),ct);
            return actor.Id;
        },ct);
        return await ReadAsync(actor.Id,ct);
    }

    public async Task RequireAsync(AuthenticatedActor actor,CancellationToken ct)
    {
        if(!await authority.LiveCaptainAsync(actor,ct))throw AppFault.Forbidden();
    }

    private async Task RequirePendingAsync(Guid captain,CancellationToken ct)
    {
        if((await directory.ObserveAsync(captain,ct)).Status!="pending")
            throw new AppFault(409,"state_conflict","اعتُمد حسابك، ولتعديل هذه البيانات تواصل مع الدعم");
    }

    private async Task<Captain> ReadAsync(Guid captain,CancellationToken ct)
    {
        db.ChangeTracker.Clear();
        await using var tx=await new EfUnitOfWork(db).BeginAsync(FleetTransaction.LockKey,ct);
        var result=await directory.ObserveAsync(captain,ct);
        await tx.CommitAsync(ct);
        return result;
    }
}
