using Microsoft.AspNetCore.Mvc.Filters;
using protectZ.domain.Common.Exceptions;

namespace protectZ.api.Common.Security;

/// <summary>
/// For endpoints that are authorized by a cookie. Another site can send a form with the cookie, but it cannot add a
/// custom header without a CORS permission that this API does not give. SameSite=Strict on the cookie is the first defence.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class RequireCsrfHeaderAttribute : Attribute, IResourceFilter
{
    public const string Header = "X-CSRF-Protection";

    public void OnResourceExecuting(ResourceExecutingContext context)
    {
        if (context.HttpContext.Request.Headers[Header] != "1")
            throw new ForbiddenException($"The {Header} header is required.", "csrf_header_missing");
    }

    public void OnResourceExecuted(ResourceExecutedContext context) { }
}
