namespace protectZ.application.Common.Security;

/// <summary>
/// Limits how much work the users of one organization can ask for. It is checked after membership, because the
/// organization in a request is only a selector: counting before the check would let anyone use up another tenant's quota.
/// The API replaces the default, which allows everything.
/// </summary>
public interface IOrganizationRequestLimit
{
    /// <exception cref="domain.Common.Exceptions.TooManyRequestsException">The organization has used its quota.</exception>
    Task EnforceAsync(Guid organizationId, CancellationToken ct);
}

internal sealed class NoOrganizationRequestLimit : IOrganizationRequestLimit
{
    public Task EnforceAsync(Guid organizationId, CancellationToken ct) => Task.CompletedTask;
}
