using System.Buffers.Text;
using System.Globalization;
using System.Text;

namespace protectZ.application.Common;

public sealed record Page<T>(IReadOnlyList<T> Items, string? NextCursor)
{
    public Page<TResult> Map<TResult>(Func<T, TResult> map) => new([.. Items.Select(map)], NextCursor);
}

/// <summary>Keyset position. It is not a security boundary: tenant scoping is applied by the query itself.</summary>
public readonly record struct Cursor(DateTimeOffset CreatedAt, Guid Id)
{
    public string Encode() => Base64Url.EncodeToString(
        Encoding.UTF8.GetBytes(string.Create(CultureInfo.InvariantCulture, $"{CreatedAt.UtcTicks}|{Id:N}")));

    public static bool TryDecode(string? text, out Cursor cursor)
    {
        cursor = default;
        if (string.IsNullOrEmpty(text) || text.Length > 128 || !Base64Url.IsValid(text)) return false;
        var parts = Encoding.UTF8.GetString(Base64Url.DecodeFromChars(text)).Split('|');
        if (parts.Length != 2
            || !long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var ticks)
            || ticks > DateTimeOffset.MaxValue.UtcTicks
            || !Guid.TryParseExact(parts[1], "N", out var id)) return false;
        cursor = new Cursor(new DateTimeOffset(ticks, TimeSpan.Zero), id);
        return true;
    }
}

public static class PageLimit
{
    public const int Default = 25;
    public const int Max = 100;

    /// <summary>Null means default. Out-of-range values are rejected, not silently changed.</summary>
    public static bool TryResolve(int? requested, out int limit)
    {
        limit = requested ?? Default;
        return limit is >= 1 and <= Max;
    }
}
