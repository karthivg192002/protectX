using System.Globalization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace protectZ.api.Common.OpenApi;

/// <summary>
/// OpenAPI 3.1 document generated from the controllers, at /openapi/v1.json. The frontend generates its API types from it,
/// and Access.Tests compares it with docs/05-api/openapi-v1.json, so every change of the contract is reviewed.
/// </summary>
public static class ApiDescription
{
    public const string Path = "/openapi/{documentName}.json";
    private const string Bearer = "bearer";

    public static IServiceCollection AddApiDescription(this IServiceCollection services) =>
        services.AddOpenApi(options =>
        {
            options.OpenApiVersion = OpenApiSpecVersion.OpenApi3_1;
            options.AddDocumentTransformer((document, _, _) =>
            {
                document.Info = new OpenApiInfo
                {
                    Title = "protectZ API", Version = "v1",
                    Description = "Conventions: docs/05-api/01-api-standards.md. Errors are RFC 9457 Problem Details with code and correlationId.",
                };
                // The address the document was fetched from would make it differ between machines.
                document.Servers = [];
                document.Components ??= new OpenApiComponents();
                document.Components.SecuritySchemes = new Dictionary<string, IOpenApiSecurityScheme>
                {
                    [Bearer] = new OpenApiSecurityScheme { Type = SecuritySchemeType.Http, Scheme = "bearer", BearerFormat = "JWT" },
                };
                return Task.CompletedTask;
            });
            options.AddOperationTransformer(async (operation, context, ct) =>
            {
                var metadata = context.Description.ActionDescriptor.EndpointMetadata;
                // Endpoints need a signed-in user unless they say otherwise; see ApiExtensions.UseApi.
                if (!metadata.OfType<IAllowAnonymous>().Any())
                    operation.Security = [new OpenApiSecurityRequirement { [new OpenApiSecuritySchemeReference(Bearer, context.Document)] = [] }];
                if (metadata.OfType<IdempotencyKeyAttribute>().Any())
                {
                    operation.Parameters ??= [];
                    operation.Parameters.Add(new OpenApiParameter
                    {
                        Name = IdempotencyKeyAttribute.Header, In = ParameterLocation.Header, Required = true,
                        Description = "A new value for each operation, the same when it is repeated. Kept 24 hours.",
                        Schema = new OpenApiSchema { Type = JsonSchemaType.String, MaxLength = IdempotencyKeyAttribute.MaxLength },
                    });
                }
                // The API reads and writes JSON only; the formatters also list text/json and text/plain.
                OnlyJson(operation.RequestBody?.Content);
                foreach (var response in operation.Responses?.Values.AsEnumerable() ?? []) OnlyJson(response.Content);

                // Such as sign-in, which answers with tokens or with an MFA challenge.
                foreach (var status in metadata.OfType<ProducesResponseTypeAttribute>().GroupBy(p => p.StatusCode).Where(g => g.Count() > 1))
                {
                    var choices = new List<IOpenApiSchema>();
                    foreach (var produced in status) choices.Add(await context.GetOrCreateSchemaAsync(produced.Type, null, ct));
                    if (operation.Responses?.TryGetValue(status.Key.ToString(CultureInfo.InvariantCulture), out var response) == true
                        && response.Content?.TryGetValue("application/json", out var media) == true && media is OpenApiMediaType json)
                        json.Schema = new OpenApiSchema { OneOf = choices };
                }

                operation.Responses ??= [];
                operation.Responses["default"] = new OpenApiResponse
                {
                    Description = "Problem Details (RFC 9457)",
                    Content = new Dictionary<string, OpenApiMediaType> { ["application/problem+json"] = new() { Schema = await Problem(context, ct) } },
                };
            });
        });

    private static void OnlyJson(IDictionary<string, OpenApiMediaType>? content)
    {
        foreach (var type in content?.Keys.Where(k => k != "application/json").ToList() ?? []) content!.Remove(type);
    }

    /// <summary>Problem Details with the members that ApiExtensions and GlobalExceptionHandler add, once in the components.</summary>
    private static async Task<IOpenApiSchema> Problem(OpenApiOperationTransformerContext context, CancellationToken ct)
    {
        const string Name = "ProblemDetails";
        var document = context.Document ?? throw new InvalidOperationException("The OpenAPI document is not available.");
        document.Components ??= new OpenApiComponents();
        document.Components.Schemas ??= new Dictionary<string, IOpenApiSchema>();
        if (!document.Components.Schemas.ContainsKey(Name)) document.Components.Schemas[Name] = await ProblemSchema(context, ct);
        return new OpenApiSchemaReference(Name, document);
    }

    private static async Task<IOpenApiSchema> ProblemSchema(OpenApiOperationTransformerContext context, CancellationToken ct)
    {
        var schema = (OpenApiSchema)await context.GetOrCreateSchemaAsync(typeof(ProblemDetails), null, ct);
        schema.Properties ??= new Dictionary<string, IOpenApiSchema>();
        schema.Properties["code"] = new OpenApiSchema { Type = JsonSchemaType.String, Description = "Stable error code, such as validation_failed." };
        schema.Properties["correlationId"] = new OpenApiSchema { Type = JsonSchemaType.String, Description = "Also in the X-Correlation-Id header." };
        schema.Properties["errors"] = new OpenApiSchema
        {
            Type = JsonSchemaType.Object, Description = "Only for 400: messages per field.",
            AdditionalProperties = new OpenApiSchema { Type = JsonSchemaType.Array, Items = new OpenApiSchema { Type = JsonSchemaType.String } },
        };
        schema.Required = new HashSet<string> { "status", "code", "correlationId" };
        return schema;
    }

    /// <summary>In Development, or when OpenApi:Enabled is true. Production does not need to describe itself to everyone.</summary>
    public static void MapApiDescription(this WebApplication app)
    {
        if (app.Configuration.GetValue("OpenApi:Enabled", app.Environment.IsDevelopment()))
            app.MapOpenApi(Path).AllowAnonymous();
    }
}
