using System.ComponentModel.DataAnnotations;
using System.Net.Mail;

namespace protectZ.api.Common;

/// <summary>A plain address, without a display name or anything that could change the email's headers.</summary>
[AttributeUsage(AttributeTargets.Parameter)]
public sealed class EmailAddressOnlyAttribute() : ValidationAttribute("Enter a valid email address.")
{
    public override bool IsValid(object? value) => value is not string text
        || (MailAddress.TryCreate(text.Trim(), out var address) && address.Address == text.Trim() && !text.Any(char.IsControl));
}

/// <summary>PostgreSQL rejects NUL characters, and others can disturb logs and screens.</summary>
[AttributeUsage(AttributeTargets.Parameter)]
public sealed class NoControlCharactersAttribute() : ValidationAttribute("Control characters are not allowed.")
{
    public override bool IsValid(object? value) => value is not string text || !text.Any(char.IsControl);
}
