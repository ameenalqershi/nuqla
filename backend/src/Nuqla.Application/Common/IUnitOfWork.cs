namespace Nuqla.Application.Common;

public interface IUnitOfWork
{
    Task<IWorkTransaction> BeginAsync(string lockKey, CancellationToken ct);
    Task SaveAsync(CancellationToken ct);
}
public interface IWorkTransaction : IAsyncDisposable
{
    Task CommitAsync(CancellationToken ct);
}
