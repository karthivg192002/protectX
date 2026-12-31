using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using protectZ.api.Common;
using protectZ.application.Common.Persistence;
using protectZ.application.Modules.Organizations;
using ValidationException = protectZ.domain.Common.Exceptions.ValidationException;

namespace protectZ.api.Modules.Organizations;

public sealed record CreateOrganizationRequest(
    [Required, StringLength(200, MinimumLength = 1), NoControlCharacters] string Name,
    [Required, AllowedValues("personal", "organization")] string Kind);

/// <summary>Fields that are left out keep their value. Settings are replaced as a whole.</summary>
public sealed record UpdateOrganizationRequest(
    [StringLength(200, MinimumLength = 1), NoControlCharacters, RegularExpression(@".*\S.*", ErrorMessage = "Enter a name.")] string? Name,
    JsonElement? Settings)
{
    private const int MaxSettingsLength = 16 * 1024;

    public string? SettingsText()
    {
        if (Settings is not { } value) return null;
        var text = value.GetRawText();
        if (value.ValueKind != JsonValueKind.Object || text.Length > MaxSettingsLength)
            throw new ValidationException("settings", $"Send a JSON object of at most {MaxSettingsLength} characters.");
        // PostgreSQL cannot store this character in jsonb.
        if (text.Contains(@"\u0000", StringComparison.OrdinalIgnoreCase))
            throw new ValidationException("settings", "The NUL character is not allowed.");
        return text;
    }
}

public sealed record InviteRequest([Required, MaxLength(254), EmailAddressOnly] string Email, [Required] Guid? RoleId);

public sealed record AcceptInvitationRequest([Required, MaxLength(100)] string Token);

public sealed record ChangeMemberRequest([Required, MaxLength(20)] IReadOnlyList<Guid> RoleIds);

public sealed record OrganizationResponse(Guid Id, string Name, string Slug, string Kind, DateTimeOffset CreatedAt)
{
    public static OrganizationResponse From(OrganizationSummary o) => new(o.Id, o.Name, o.Slug, EnumText.ToText(o.Kind), o.CreatedAt);
}

public sealed record OrganizationDetailsResponse(
    Guid Id, string Name, string Slug, string Kind, JsonElement Settings, DateTimeOffset CreatedAt,
    IReadOnlyList<string> Roles, IReadOnlyList<string> Permissions)
{
    public static OrganizationDetailsResponse From(OrganizationDetails o)
    {
        using var settings = JsonDocument.Parse(o.Settings);
        return new(o.Id, o.Name, o.Slug, EnumText.ToText(o.Kind), settings.RootElement.Clone(), o.CreatedAt, o.Roles, o.Permissions);
    }
}

public sealed record MemberResponse(
    Guid Id, Guid UserId, string Email, string DisplayName, string Status, IReadOnlyList<MemberRoleInfo> Roles, DateTimeOffset CreatedAt)
{
    public static MemberResponse From(MemberInfo m) => new(m.Id, m.UserId, m.Email, m.DisplayName, EnumText.ToText(m.Status), m.Roles, m.CreatedAt);
}

