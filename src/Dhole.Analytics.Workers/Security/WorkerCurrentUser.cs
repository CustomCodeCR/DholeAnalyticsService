using CustomCodeFramework.Core.Abstractions;

namespace Dhole.Analytics.Workers.Security;

// A background process never inherits an authenticated business user's scopes.
internal sealed class WorkerCurrentUser : ICurrentUser
{
    public bool IsAuthenticated => false;
    public string? UserId => null;
    public string? Email => null;
    public string? UserName => "Dhole.Analytics.Worker";
    public string? UserType => "Worker";
    public string? SessionId => null;
    public int? TokenVersion => null;
    public IReadOnlyCollection<string> Roles => [];
    public IReadOnlyCollection<string> Permissions => [];
    public IReadOnlyCollection<string> Scopes => [];
}
