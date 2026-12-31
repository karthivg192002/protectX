using protectZ.application.Common.Persistence;
using protectZ.domain.Common.Exceptions;

namespace protectZ.api.Common;

public static class EnumInput
{
    /// <summary>Reads a value such as ip_address. The error lists the values that are allowed.</summary>
    public static TEnum Parse<TEnum>(string text, string field) where TEnum : struct, Enum =>
        EnumText.TryParse<TEnum>(text) ?? throw new ValidationException(
            field, $"Use one of: {string.Join(", ", Enum.GetValues<TEnum>().Select(EnumText.ToText))}.");

    public static TEnum? ParseOptional<TEnum>(string? text, string field) where TEnum : struct, Enum =>
        text is null ? null : Parse<TEnum>(text, field);
}
