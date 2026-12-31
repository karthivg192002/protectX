using protectZ.application.Common;
using protectZ.domain.Common.Exceptions;

namespace protectZ.api.Common;

public static class Paging
{
    /// <summary>Reads the limit and cursor of a list request. Bad values are a 400, not silently changed.</summary>
    public static (int Limit, Cursor? After) Parse(int? limit, string? cursor)
    {
        if (!PageLimit.TryResolve(limit, out var size)) throw new ValidationException("limit", $"Use 1 to {PageLimit.Max}.");
        if (cursor is null) return (size, null);
        return Cursor.TryDecode(cursor, out var after) ? (size, after) : throw new ValidationException("cursor", "Not a valid cursor.");
    }
}
