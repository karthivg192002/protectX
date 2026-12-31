namespace protectZ.application.Common.Security;

/// <summary>The signed-in user behind a request, as the database knows it now.</summary>
public sealed record Actor(Guid UserId, bool MfaVerified, string CorrelationId);
