using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Authorization;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Support;
using Nuqla.Infrastructure.CaptainOnboarding;
using Nuqla.Infrastructure.Persistence;
using Nuqla.Infrastructure.Support;

namespace Nuqla.Infrastructure.Identity;

/// <summary>Every permission the contract defines for control operations.</summary>
public sealed record ControlPermissionCatalog(IReadOnlyList<string> All)
{
    /// <summary>What any signed-in staff member needs, whatever their role.</summary>
    public static readonly string[] Basics=["id-01.logout","eng-02.listNotifications","eng-02.readNotification","cus-02.listCities"];
}

/// <summary>Staff accounts, roles and their city. Nobody can change their own access,
/// hand out a permission they do not hold, or reach outside their own city.</summary>
public sealed class StaffService(NuqlaDbContext db,TimeProvider clock,IIdempotentCommand commands,ISecretService secrets,
    ControlPermissionCatalog catalog,CaptainRegistrationPolicy cities)
{
    private const string Lock="staff-administration";
    public static readonly TimeSpan ActivationLifetime=TimeSpan.FromHours(72);

    public async Task<StaffRolePage> ListRolesAsync(AuthenticatedActor actor,string? cursor,int limit,CancellationToken ct)
    {
        await ScopeAsync(actor,"id-02.listStaffRoles",ct);
        var after=-1;
        if(limit is <1 or >100||cursor is not null&&!int.TryParse(cursor,out after))throw AppFault.Invalid("حدود الصفحة غير صالحة");
        var rows=await db.Set<StaffRoleRecord>().AsNoTracking().Where(r=>r.Position>after).OrderBy(r=>r.Position).Take(limit+1).ToListAsync(ct);
        return new(rows.Take(limit).Select(Wire).ToArray(),rows.Count>limit?rows[limit-1].Position.ToString(System.Globalization.CultureInfo.InvariantCulture):null);
    }

    public async Task<StaffPage> ListAsync(AuthenticatedActor actor,string? cursor,int limit,CancellationToken ct)
    {
        var scope=await ScopeAsync(actor,"id-02.listStaff",ct);
        Guid? after=null;
        if(limit is <1 or >100)throw AppFault.Invalid("حد الصفحة غير صالح");
        if(cursor is not null)after=Guid.TryParseExact(cursor,"N",out var id)?id:throw AppFault.Invalid("مؤشر الصفحة غير صالح");
        var rows=await (from a in db.Set<StaffAssignment>().AsNoTracking()
            join account in db.Set<UserAccount>().AsNoTracking() on a.ActorId equals account.Id
            where (scope.CityId==null||a.CityId==scope.CityId)&&(after==null||a.ActorId.CompareTo(after.Value)>0)
            orderby a.ActorId select new{a,account}).Take(limit+1).ToListAsync(ct);
        return new(rows.Take(limit).Select(r=>Wire(r.a,r.account)).ToArray(),rows.Count>limit?rows[limit-1].a.ActorId.ToString("N"):null);
    }

    public async Task<Staff> CreateAsync(AuthenticatedActor actor,StaffInput request,string key,CancellationToken ct)
    {
        var name=Name(request.Name);var email=Email(request.Email);
        if(request.Active==false||request.ResetAccess==true)throw AppFault.Invalid("بيانات الموظف الجديد غير صالحة");
        StaffAssignment scope=null!;
        var id=await commands.ExecuteAsync(actor.Id,"createStaff",key,request,Lock,async()=>
            scope=await ScopeAsync(actor,"id-02.createStaff",ct),async()=>
        {
            var role=await AssignableAsync(actor,scope,request,ct);
            if(await db.Set<StaffAssignment>().AnyAsync(a=>a.Email==email,ct)||await db.Set<AdminCredential>().AnyAsync(a=>a.Email==email,ct))
                throw new AppFault(409,"state_conflict","البريد مستخدم لموظف آخر");
            var now=clock.GetUtcNow();
            var account=new UserAccount(Guid.NewGuid(),"admin:"+Guid.NewGuid().ToString("N")[..12],"control",now);
            account.UpdateProfile(name,email,null);account.SetPermissions(Effective(role));
            var staff=new StaffAssignment(account.Id,role.Id,request.CityId,email,actor.Id,now);
            staff.IssueActivation(Guid.NewGuid(),now+ActivationLifetime);
            db.AddRange(account,staff,new AuditEntry(actor.Id,"staff.create","staff",account.Id,null,Describe(role,staff,account),now));
            return account.Id;
        },ct);
        // A repeat shows the person only while they and this administrator still share a city.
        if(scope.CityId is {} city&&!await db.Set<StaffAssignment>().AnyAsync(a=>a.ActorId==id&&a.CityId==city,ct))throw AppFault.Missing();
        return await ReadAsync(id,true,ct);
    }

    public async Task<Staff> UpdateAsync(AuthenticatedActor actor,Guid id,StaffInput request,long version,CancellationToken ct)
    {
        var name=Name(request.Name);var email=Email(request.Email);
        await using(var tx=await new EfUnitOfWork(db).BeginAsync(Lock,ct))
        {
            var scope=await ScopeAsync(actor,"id-02.updateStaff",ct);
            if(id==actor.Id)throw new AppFault(403,"forbidden","لا يمكنك تعديل صلاحياتك بنفسك");
            var staff=await db.Set<StaffAssignment>().SingleOrDefaultAsync(a=>a.ActorId==id,ct)??throw AppFault.Missing();
            if(scope.CityId is {} city&&staff.CityId!=city)throw AppFault.Missing();
            var current=await db.Set<StaffRoleRecord>().SingleAsync(r=>r.Id==staff.RoleId,ct);
            if(current.Owner)throw AppFault.Forbidden();
            if(staff.Version!=version)throw AppFault.Version();
            if(staff.Email!=email)throw AppFault.Invalid("لا يمكن تغيير بريد الموظف. أنشئ حسابًا جديدًا");
            var role=await AssignableAsync(actor,scope,request,ct);
            var account=await db.Set<UserAccount>().SingleAsync(a=>a.Id==id,ct);
            var before=Describe(current,staff,account);var now=clock.GetUtcNow();
            staff.Reassign(role.Id,request.CityId,actor.Id,now);
            if(account.FullName!=name)account.UpdateProfile(name,email,account.EmergencyPhone);
            Allow(account,Effective(role),actor,now,request.Active!=false&&(account.Status=="active"||request.Active==true));
            if(request.Active==false&&account.Status=="active")account.Suspend();
            if(request.Active==true&&account.Status!="active")account.Reactivate();
            var credential=await db.Set<AdminCredential>().SingleOrDefaultAsync(c=>c.ActorId==id,ct);
            if(request.ResetAccess==true)
            {
                // The old password and authenticator stop working immediately.
                credential?.Replace(secrets.HashPassword(secrets.NewToken()),((SecretService)secrets).ProtectTotp(SecretService.NewTotpSecret()));
                staff.IssueActivation(Guid.NewGuid(),now+ActivationLifetime);
            }
            if(request.ResetAccess==true||request.Active==false)
                foreach(var session in await db.Set<LoginSession>().Where(s=>s.ActorId==id&&s.RevokedAt==null).ToListAsync(ct))session.End(now);
            db.Add(new AuditEntry(actor.Id,request.ResetAccess==true?"staff.resetAccess":"staff.update","staff",id,before,Describe(role,staff,account),now));
            await tx.CommitAsync(ct);
        }
        return await ReadAsync(id,request.ResetAccess==true,ct);
    }

    public async Task<StaffRole> UpdateRoleAsync(AuthenticatedActor actor,Guid id,StaffRoleInput request,long version,CancellationToken ct)
    {
        var name=Name(request.Name);
        var permissions=(request.Permissions??[]).Distinct(StringComparer.Ordinal).ToArray();
        if(permissions.Length is 0 or >256||permissions.Any(p=>!catalog.All.Contains(p,StringComparer.Ordinal)))throw AppFault.Invalid("الصلاحيات غير صالحة");
        await using var tx=await new EfUnitOfWork(db).BeginAsync(Lock,ct);
        var scope=await ScopeAsync(actor,"id-02.updateStaffRole",ct);
        // A role is shared by every city, so only city-wide administrators may change it.
        if(scope.CityId is not null||scope.RoleId==id)throw new AppFault(403,"forbidden","لا يمكنك تعديل هذا الدور");
        var role=await db.Set<StaffRoleRecord>().SingleOrDefaultAsync(r=>r.Id==id,ct)??throw AppFault.Missing();
        if(role.Owner||permissions.Except(role.Permissions).Any(p=>!actor.Permissions.Contains(p,StringComparer.Ordinal)))throw AppFault.Forbidden();
        if(role.Version!=version)throw AppFault.Version();
        var before=role.Name+": "+string.Join(", ",role.Permissions);
        role.Update(name,permissions);
        var effective=Effective(role);
        foreach(var account in await (from a in db.Set<StaffAssignment>() join x in db.Set<UserAccount>() on a.ActorId equals x.Id
            where a.RoleId==id select x).ToListAsync(ct))Allow(account,effective,actor,clock.GetUtcNow(),account.Status=="active");
        db.Add(new AuditEntry(actor.Id,"role.update","staffRole",id,before,role.Name+": "+string.Join(", ",role.Permissions),clock.GetUtcNow()));
        await tx.CommitAsync(ct);
        return Wire(role);
    }

    /// <summary>New rights count at once here; the notice lets the open app of a working
    /// colleague ask for them now instead of when its session is next renewed.</summary>
    private void Allow(UserAccount account,string[] permissions,AuthenticatedActor by,DateTimeOffset now,bool tell)
    {
        var changed=!permissions.ToHashSet(StringComparer.Ordinal).SetEquals(account.Permissions);
        account.SetPermissions(permissions);
        if(!changed||!tell||account.Id==by.Id)return;
        var (title,body)=account.Language=="en"?("Your access changed","What you may do in the control app was updated.")
            :("تغيّرت صلاحياتك","حدّثت الإدارة ما يمكنك عمله في تطبيق الإدارة.");
        new SupportNoticeStore(db).Stage(new RecipientNotice(account.Id,title,body,"access",now),account.PushEnabled);
    }

    /// <summary>The new staff member chooses a password and receives an authenticator
    /// secret. The same code may be repeated until the first successful sign-in.</summary>
    public async Task<StaffActivation> ActivateAsync(StaffActivationRequest request,CancellationToken ct)
    {
        var email=request.Email?.Trim().ToLowerInvariant()??"";
        if(request.Password is not {Length:>=12 and <=256})throw AppFault.Invalid("اختر كلمة مرور من 12 حرفًا على الأقل");
        if(email.Length is 0 or >254||request.ActivationCode is not {Length:<=64} code)throw Refused();
        await using var tx=await new EfUnitOfWork(db).BeginAsync("admin-login:"+email,ct);
        var staff=await db.Set<StaffAssignment>().SingleOrDefaultAsync(a=>a.Email==email,ct);
        var now=clock.GetUtcNow();
        if(staff is null||!staff.CanActivate(now)||
            !await db.Set<UserAccount>().AnyAsync(a=>a.Id==staff.ActorId&&a.Status=="active"&&a.Role=="control",ct))throw Refused();
        if(!CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(Code(staff)),Encoding.UTF8.GetBytes(code.Trim().ToUpperInvariant())))
        {
            staff.FailActivation();await tx.CommitAsync(ct);throw Refused();
        }
        var credential=await db.Set<AdminCredential>().SingleOrDefaultAsync(c=>c.ActorId==staff.ActorId,ct);
        if(credential?.Used==true)throw Refused();
        var totp=SecretService.NewTotpSecret();
        var hash=secrets.HashPassword(request.Password);var protectedTotp=((SecretService)secrets).ProtectTotp(totp);
        if(credential is null)db.Add(new AdminCredential(staff.ActorId,email,hash,protectedTotp));
        else credential.Replace(hash,protectedTotp);
        await tx.CommitAsync(ct);
        return new(totp,$"otpauth://totp/{Uri.EscapeDataString("NUQLA:"+email)}?secret={totp}&issuer=NUQLA");
    }

    private async Task<StaffAssignment> ScopeAsync(AuthenticatedActor actor,string permission,CancellationToken ct)
    {
        var now=clock.GetUtcNow();
        var scope=actor.Role!="control"?null:await (from a in db.Set<StaffAssignment>().AsNoTracking()
            join account in db.Set<UserAccount>().AsNoTracking() on a.ActorId equals account.Id
            join session in db.Set<LoginSession>().AsNoTracking() on account.Id equals session.ActorId
            where a.ActorId==actor.Id&&account.Status=="active"&&account.Role=="control"&&account.Permissions.Contains(permission)&&
                session.Id==actor.SessionId&&session.RevokedAt==null&&session.UsedAt==null&&session.AccessExpiresAt>now
            select a).SingleOrDefaultAsync(ct);
        return scope??throw AppFault.Forbidden();
    }

    private async Task<StaffRoleRecord> AssignableAsync(AuthenticatedActor actor,StaffAssignment scope,StaffInput request,CancellationToken ct)
    {
        if(!cities.Cities.Any(c=>c.Id==request.CityId&&c.Enabled))throw AppFault.Invalid("اختر مدينة متاحة");
        if(scope.CityId is {} city&&city!=request.CityId)throw new AppFault(403,"forbidden","المدينة خارج نطاقك");
        var role=await db.Set<StaffRoleRecord>().SingleOrDefaultAsync(r=>r.Id==request.RoleId,ct)??throw AppFault.Invalid("اختر دورًا متاحًا");
        if(role.Owner||Effective(role).Any(p=>!actor.Permissions.Contains(p,StringComparer.Ordinal)))
            throw new AppFault(403,"forbidden","الدور يتجاوز صلاحياتك");
        return role;
    }

    private async Task<Staff> ReadAsync(Guid id,bool reveal,CancellationToken ct)
    {
        db.ChangeTracker.Clear();
        var staff=await db.Set<StaffAssignment>().AsNoTracking().SingleAsync(a=>a.ActorId==id,ct);
        var result=Wire(staff,await db.Set<UserAccount>().AsNoTracking().SingleAsync(a=>a.Id==id,ct));
        var used=await db.Set<AdminCredential>().AsNoTracking().AnyAsync(c=>c.ActorId==id&&c.LastTotpStep>=0,ct);
        return reveal&&!used&&staff.CanActivate(clock.GetUtcNow())?result with{ActivationCode=Code(staff),ActivationExpiresAt=staff.ActivationExpiresAt}:result;
    }

    // Derived from a server key, so the code itself is never stored.
    private string Code(StaffAssignment staff)
    {
        var digest=secrets.HashCode(staff.ActivationNonce!.Value,"staff-activation:"+staff.ActorId).ToUpperInvariant();
        return "NQ-"+string.Join('-',Enumerable.Range(0,4).Select(i=>digest.Substring(i*4,4)));
    }

    private static string[] Effective(StaffRoleRecord role)=>role.Permissions.Union(ControlPermissionCatalog.Basics,StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
    private static string Describe(StaffRoleRecord role,StaffAssignment staff,UserAccount account)=>$"{account.FullName} | {role.Name} | {staff.CityId} | {account.Status}";
    private static StaffRole Wire(StaffRoleRecord r)=>new(r.Id,r.Name,r.Permissions,r.Version,r.Description);
    private static Staff Wire(StaffAssignment a,UserAccount u)=>new(u.Id,u.FullName,a.Email,u.Permissions,u.Status=="active",a.Version,a.Email,a.RoleId,a.CityId);
    private static string Name(string? value)=>PersonDetails.Name(value);
    private static string Email(string? value)=>PersonDetails.Email(value?.Trim().ToLowerInvariant());
    private static AppFault Refused()=>new(401,"invalid_credentials","رمز التفعيل غير صحيح أو انتهت صلاحيته");
}
