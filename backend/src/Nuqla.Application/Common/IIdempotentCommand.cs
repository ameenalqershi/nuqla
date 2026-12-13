namespace Nuqla.Application.Common;

/// <summary>Executes a command and its replay record in the same database transaction.</summary>
public interface IIdempotentCommand
{
    Task<T> ExecuteAsync<T>(Guid actor, string operation, string key, object payload,
        string resourceLock, Func<Task<T>> execute, CancellationToken ct);
}
