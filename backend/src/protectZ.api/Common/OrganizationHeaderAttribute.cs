using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace protectZ.api.Common;

/// <summary>
/// Reads the organization from the X-Organization-Id header. The value is only a selector: the service checks membership.
/// </summary>
[AttributeUsage(AttributeTargets.Parameter)]
public sealed class OrganizationHeaderAttribute : ModelBinderAttribute
{
    public OrganizationHeaderAttribute() : base(typeof(Binder))
    {
        // Describes the parameter as this header in the OpenAPI document; the binder below still reads it.
        BindingSource = BindingSource.Header;
        Name = Header;
    }

    public const string Header = "X-Organization-Id";

    private sealed class Binder : IModelBinder
    {
        public Task BindModelAsync(ModelBindingContext context)
        {
            if (Guid.TryParse(context.HttpContext.Request.Headers[Header], out var id)) context.Result = ModelBindingResult.Success(id);
            else context.ModelState.AddModelError("organizationId", $"Send the {Header} header with an organization ID.");
            return Task.CompletedTask;
        }
    }
}
