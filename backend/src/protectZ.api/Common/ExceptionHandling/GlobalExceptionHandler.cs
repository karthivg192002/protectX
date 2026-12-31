using Microsoft.AspNetCore.Diagnostics;
using protectZ.api.Common.RateLimiting;
using protectZ.domain.Common.Exceptions;

namespace protectZ.api.Common.ExceptionHandling;

/// <summary>
/// The only place that turns exceptions into responses (RFC 9457 Problem Details). Controllers and services must not
/// catch exceptions just to build a response. Text of unexpected exceptions is logged and never returned.
/// </summary>
internal sealed partial class GlobalExceptionHandler(
    IProblemDetailsService problems, ILogger<GlobalExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext context, Exception exception, CancellationToken ct)
    {
        var (status, title) = exception switch
        {
            ValidationException => (StatusCodes.Status400BadRequest, "Validation failed"),
            UnauthenticatedException => (StatusCodes.Status401Unauthorized, "Unauthenticated"),
            ForbiddenException => (StatusCodes.Status403Forbidden, "Forbidden"),
            NotFoundException => (StatusCodes.Status404NotFound, "Not found"),
            ConflictException => (StatusCodes.Status409Conflict, "Conflict"),
            PreconditionFailedException => (StatusCodes.Status412PreconditionFailed, "Changed in the meantime"),
            PreconditionRequiredException => (StatusCodes.Status428PreconditionRequired, "If-Match required"),
            TooManyRequestsException => (StatusCodes.Status429TooManyRequests, "Too many requests"),
            BadHttpRequestException bad => (bad.StatusCode, "Bad request"),
            _ => (StatusCodes.Status500InternalServerError, "Unexpected error"),
        };

        // .NET 10 no longer logs exceptions that a handler has handled, so this is the only record of a fault.
        if (status >= 500) LogUnexpected(exception);
        else LogRejected(status, title);

        var problem = new ProblemDetailsContext
        {
            HttpContext = context,
            ProblemDetails = { Status = status, Title = title },
        };
        if (exception is DomainException domain)
        {
            problem.ProblemDetails.Detail = domain.Message;
            problem.ProblemDetails.Extensions["code"] = domain.Code;
        }
        if (exception is ValidationException validation)
            problem.ProblemDetails.Extensions["errors"] = validation.Errors;

        context.Response.StatusCode = status;
        if (exception is TooManyRequestsException { RetryAfter: { } retry })
            context.Response.Headers.RetryAfter = RequestLimits.Seconds(retry);
        // False when the client does not accept JSON. The status alone is then the answer; rethrowing would make it a 500.
        await problems.TryWriteAsync(problem);
        return true;
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Unexpected exception")]
    private partial void LogUnexpected(Exception exception);

    [LoggerMessage(Level = LogLevel.Information, Message = "Request rejected with {Status} {Title}")]
    private partial void LogRejected(int status, string title);
}
