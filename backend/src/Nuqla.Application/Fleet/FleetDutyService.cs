using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Fleet;

namespace Nuqla.Application.Fleet;

/// <summary>Self-service captain operations; identity and eligibility are obtained
/// from authenticated context and server persistence, never from request payloads.</summary>
public sealed class FleetDutyService(IFleetDutyStore store, IFleetEligibilitySource eligibility,
    IUnitOfWork work, TimeProvider clock)
{
    public Task<DutySnapshot> SetAvailabilityAsync(AuthenticatedActor actor, Availability request,
        long version, CancellationToken ct)
        => AvailabilityAsync(actor,request,version,false,ct);

    // A verified HTTP composition owns the outer fleet transaction and live
    // session fence, and compares its aggregate projection version separately.
    public Task<DutySnapshot> StageAvailabilityAsync(AuthenticatedActor actor,Availability request,
        long dutyVersion,CancellationToken ct)
        => AvailabilityAsync(actor,request,dutyVersion,true,ct);

    private Task<DutySnapshot> AvailabilityAsync(AuthenticatedActor actor,Availability request,
        long version,bool staged,CancellationToken ct)
    {
        RequireCaptain(actor);
        if (request.HomeDestination is not null || request.HomewardUntil is not null)
            throw AppFault.Invalid("استخدم إجراء وضع العودة لتحديد الوجهة");
        if (request.State != "break" && (request.BreakUntil is not null || request.ResumeMode is not null))
            throw AppFault.Invalid("خيارات الاستراحة تتطلب حالة الاستراحة");
        return MutateAsync(actor.Id, version, async (duty, now) =>
        {
            switch (request.State)
            {
                case "offline":
                    duty.GoOffline(version);
                    break;
                case "online":
                    var current = await eligibility.GetAsync(actor.Id, ct);
                    if (current is not { CaptainApproved: true, Vehicle: { } vehicle } ||
                        vehicle.CaptainId != actor.Id || vehicle.Approval != VehicleApproval.Approved)
                        throw NotReady(current?.CaptainApproved == true, current?.Vehicle?.CaptainId == actor.Id ? current.Vehicle : null);
                    duty.GoOnline(version, true, vehicle, now);
                    break;
                case "break":
                    if (request.BreakUntil is not { } until || until <= now)
                        throw AppFault.Invalid("وقت انتهاء الاستراحة غير صالح");
                    var resume = request.ResumeMode switch
                    {
                        "manual" => BreakResume.Manual,
                        "automatic" => BreakResume.Automatic,
                        _ => throw AppFault.Invalid("طريقة استئناف العمل غير صالحة")
                    };
                    duty.StartBreak(version, now, until, resume);
                    break;
                default:
                    throw AppFault.Invalid("حالة التوفر غير صالحة");
            }
        }, ct, staged);
    }

    /// Says what still keeps the captain from starting work, rather than a bare refusal.
    private static AppFault NotReady(bool approved, FleetVehicle? vehicle) => new(403, "forbidden",
        !approved ? "لم يُعتمد حسابك بعد؛ تبدأ العمل بعد اكتمال مراجعة وثائقك"
        : vehicle is null ? "سجّل مركبتك أولًا وانتظر اعتمادها لتبدأ العمل"
        : vehicle.Approval == VehicleApproval.Pending ? "مركبتك قيد المراجعة؛ تبدأ العمل بعد اعتمادها"
        : vehicle.Approval == VehicleApproval.Rejected ? "رُفضت مركبتك؛ عدّل بياناتها وأعد إرسالها لتبدأ العمل"
        : "فئة مركبتك متوقفة الآن أو تغيرت شروطها؛ سنخبرك عند عودتها، ويمكنك التواصل مع الدعم");

    public Task<DutySnapshot> SetHomewardAsync(AuthenticatedActor actor, HomewardMode request,
        long version, CancellationToken ct) => HomewardAsync(actor, request, version, false, ct);

    public Task<DutySnapshot> StageHomewardAsync(AuthenticatedActor actor, HomewardMode request,
        long dutyVersion, CancellationToken ct) => HomewardAsync(actor, request, dutyVersion, true, ct);

    private Task<DutySnapshot> HomewardAsync(AuthenticatedActor actor, HomewardMode request,
        long version, bool staged, CancellationToken ct)
    {
        RequireCaptain(actor);
        return MutateAsync(actor.Id, version, async (duty, now) =>
        {
            // Revoking consent to a stored destination must not depend on
            // continuing to satisfy the eligibility requirements for enabling it.
            if (!request.Enabled)
            {
                duty.SetHomeward(version, null, now);
                return;
            }
            var current = await eligibility.GetAsync(actor.Id, ct);
            if (current is not { CaptainApproved: true, Vehicle: { } vehicle } ||
                vehicle.CaptainId != actor.Id || vehicle.Approval != VehicleApproval.Approved ||
                duty.Snapshot.VehicleId != vehicle.Id)
                throw AppFault.Forbidden();
            duty.SetHomeward(version,
                new HomeDestination(request.Destination.Latitude, request.Destination.Longitude, request.Until), now);
        }, ct, staged);
    }

    private async Task<DutySnapshot> MutateAsync(Guid captainId, long version,
        Func<CaptainDuty, DateTimeOffset, Task> command, CancellationToken ct,bool staged=false)
    {
        if (version < 1) throw AppFault.Invalid("إصدار البيانات غير صالح");
        if(staged)
        {
            await store.RequireDispatchTransactionAsync(ct);
            return await StageMutationAsync(captainId,version,command,ct);
        }
        await using var tx = await work.BeginAsync(FleetTransaction.LockKey, ct);
        var result=await StageMutationAsync(captainId,version,command,ct);
        await tx.CommitAsync(ct);
        return result;
    }

    private async Task<DutySnapshot> StageMutationAsync(Guid captainId,long version,
        Func<CaptainDuty,DateTimeOffset,Task> command,CancellationToken ct)
    {
        var duty = await store.LoadAsync(captainId, ct);
        if (duty.Snapshot.Version != version) throw AppFault.Version();
        try { await command(duty, clock.GetUtcNow()); }
        catch (ArgumentException) { throw AppFault.Invalid("بيانات حالة الكابتن غير صالحة"); }
        catch (InvalidOperationException) { throw new AppFault(409, "state_conflict", "حالة الكابتن لا تسمح بالإجراء"); }
        await store.StageAsync(duty, version, ct);
        return duty.Snapshot;
    }

    private static void RequireCaptain(AuthenticatedActor actor)
    {
        if (actor.Id == Guid.Empty || actor.SessionId == Guid.Empty || actor.Role != "captain") throw AppFault.Forbidden();
    }
}
