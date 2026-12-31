using Microsoft.EntityFrameworkCore;
using protectZ.domain.Common.Entities;

namespace protectZ.application.Common.Persistence;

public static class PagingExtensions
{
    /// <summary>Newest first, by creation time and ID.</summary>
    public static async Task<Page<T>> ToPageAsync<T>(this IQueryable<T> query, Cursor? after, int limit, CancellationToken ct)
        where T : AppendOnlyEntity
    {
        if (after is { CreatedAt: var createdAt, Id: var id })
            query = query.Where(e => e.CreatedAt < createdAt || (e.CreatedAt == createdAt && e.Id.CompareTo(id) < 0));
        var rows = await query.AsNoTracking().OrderByDescending(e => e.CreatedAt).ThenByDescending(e => e.Id).Take(limit + 1).ToListAsync(ct);
        if (rows.Count <= limit) return new(rows, null);
        rows.RemoveAt(limit);
        return new(rows, new Cursor(rows[^1].CreatedAt, rows[^1].Id).Encode());
    }
}
