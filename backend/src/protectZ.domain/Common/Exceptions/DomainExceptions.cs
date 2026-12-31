namespace protectZ.domain.Common.Exceptions;

/// <summary>
/// Expected business failure. <paramref name="message"/> and <paramref name="code"/> are returned to the client,
/// so never put secrets or internal details in them. Throw any other exception type for unexpected faults.
/// </summary>
public abstract class DomainException(string code, string message) : Exception(message)
{
    /// <summary>Stable, machine-readable error code.</summary>
    public string Code { get; } = code;
}

public sealed class ValidationException(IReadOnlyDictionary<string, string[]> errors)
    : DomainException("validation_failed", "One or more fields are invalid.")
{
    public ValidationException(string field, string error)
        : this(new Dictionary<string, string[]> { [field] = [error] }) { }

    public IReadOnlyDictionary<string, string[]> Errors { get; } = errors;
}

/// <summary>The caller is not signed in, or the credentials are not valid. Never say which part was wrong.</summary>
public sealed class UnauthenticatedException(string message, string code = "unauthenticated") : DomainException(code, message);

public sealed class ForbiddenException(string message, string code = "forbidden") : DomainException(code, message);

/// <summary>Also used for resources of another tenant, so that their existence is not revealed.</summary>
public sealed class NotFoundException(string message, string code = "not_found") : DomainException(code, message);

/// <param name="message">Returned to the client.</param>
/// <param name="code">Stable error code.</param>
/// <param name="retryAfter">Sent as Retry-After when known.</param>
public sealed class TooManyRequestsException(string message, string code = "rate_limited", TimeSpan? retryAfter = null)
    : DomainException(code, message)
{
    public TimeSpan? RetryAfter { get; } = retryAfter;
}

/// <summary>The resource changed after the client read it.</summary>
public sealed class PreconditionFailedException(string message, string code = "precondition_failed") : DomainException(code, message);

/// <summary>The client must say which version it wants to change.</summary>
public sealed class PreconditionRequiredException(string message, string code = "precondition_required") : DomainException(code, message);

public sealed class ConflictException(string message, string code = "conflict") : DomainException(code, message);
