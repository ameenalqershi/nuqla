using Nuqla.Application.Identity;

namespace Nuqla.Application.CaptainOnboarding;

/// <summary>Read-only live session/resource scope checks before and after the
/// generic replay store. Must also permit an authorized replay after consumption
/// of an upload or review decision. No mutation, provider I/O, or retained lock.
/// The transaction participant independently rechecks authority for new writes.</summary>
public interface ICaptainCommandAccess
{
    Task<bool> CanSubmitAsync(AuthenticatedActor actor, Guid uploadId, CancellationToken ct);
    Task<bool> CanReviewDocumentAsync(AuthenticatedActor actor, Guid documentId, CancellationToken ct);
    Task<bool> CanReviewCaptainAsync(AuthenticatedActor actor, Guid captainId, CancellationToken ct);
}
