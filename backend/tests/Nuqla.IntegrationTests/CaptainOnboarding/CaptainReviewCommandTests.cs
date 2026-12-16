using Nuqla.Application.CaptainOnboarding;
using Nuqla.Application.Common;
using Nuqla.Application.Fleet;
using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;
using Nuqla.Infrastructure.CaptainOnboarding;

namespace Nuqla.IntegrationTests.CaptainOnboarding;

public sealed class CaptainReviewCommandTests
{
    // Controlled replay response: the mutation delegate must never be invoked on
    // this path. Real idempotency persistence qualification is a separate gate.
    private sealed class Replay(Guid receipt) : IIdempotentCommand
    {
        public int Calls { get; private set; }
        public Guid Actor { get; private set; }
        public string? Operation { get; private set; }
        public string? Lock { get; private set; }
        public object? Payload { get; private set; }
        public Task<T> ExecuteAsync<T>(Guid actor, string operation, string key, object payload,
            string resourceLock, Func<Task<T>> execute, CancellationToken ct)
        {
            Calls++;
            Actor = actor; Operation = operation; Lock = resourceLock; Payload = payload;
            return Task.FromResult((T)(object)receipt);
        }
    }

    private sealed class Access(params bool[] results) : ICaptainCommandAccess
    {
        private readonly Queue<bool> answers = new(results);
        public int Calls { get; private set; }
        public Guid Resource { get; private set; }
        private Task<bool> Check(Guid resource)
        {
            Calls++; Resource = resource;
            return Task.FromResult(answers.Dequeue());
        }
        public Task<bool> CanSubmitAsync(AuthenticatedActor actor, Guid uploadId, CancellationToken ct) => Check(uploadId);
        public Task<bool> CanReviewDocumentAsync(AuthenticatedActor actor, Guid documentId, CancellationToken ct) => Check(documentId);
        public Task<bool> CanReviewCaptainAsync(AuthenticatedActor actor, Guid captainId, CancellationToken ct) => Check(captainId);
    }

    [Theory]
    [InlineData("submitDocument")]
    [InlineData("reviewDocument")]
    [InlineData("reviewCaptain")]
    public async Task ReplayRequiresLiveScopeBeforeAndAfterStore(string operation)
    {
        var resource = Guid.NewGuid();
        var receipt = Guid.NewGuid();
        var actor = new AuthenticatedActor(Guid.NewGuid(), Guid.NewGuid(),
            operation == "submitDocument" ? "captain" : "control", ["cap-01.reviewDocument", "cap-01.reviewCaptain"]);
        const string key = "captain-review-key-01";
        var ct = CancellationToken.None;
        Task<Guid> Run(CaptainReviewCommands service) => operation switch
        {
            "submitDocument" => service.SubmitAsync(actor, new DocumentInput("id", resource), key, ct),
            "reviewDocument" => service.ApproveDocumentAsync(actor, resource, 3, key, ct),
            _ => service.ApproveCaptainAsync(actor, resource, 3, key, ct)
        };

        var blocked = new Replay(receipt);
        var denied = new Access(false);
        Assert.Equal(403, (await Assert.ThrowsAsync<AppFault>(() =>
            Run(new CaptainReviewCommands(blocked, null!, denied)))).Status);
        Assert.Equal(0, blocked.Calls);

        var revoked = new Replay(receipt);
        var changed = new Access(true, false);
        Assert.Equal(403, (await Assert.ThrowsAsync<AppFault>(() =>
            Run(new CaptainReviewCommands(revoked, null!, changed)))).Status);
        Assert.Equal(1, revoked.Calls);
        Assert.Equal(2, changed.Calls);

        var replay = new Replay(receipt);
        var allowed = new Access(true, true);
        Assert.Equal(receipt, await Run(new CaptainReviewCommands(replay, null!, allowed)));
        Assert.Equal(actor.Id, replay.Actor);
        Assert.Equal(operation switch
        {
            "submitDocument" => "captain.document.submit.internal.v1",
            "reviewDocument" => "captain.document.approve.internal.v1",
            _ => "captain.approve.internal.v1"
        }, replay.Operation);
        Assert.NotEqual(operation, replay.Operation);
        Assert.Equal(FleetTransaction.LockKey, replay.Lock);
        Assert.Equal(resource, allowed.Resource);
        Assert.Equal(2, allowed.Calls);
        Assert.NotNull(replay.Payload);
    }
}
