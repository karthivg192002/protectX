namespace protectZ.api.Common;

/// <summary>A short list that is never paged, with the same shape as a page.</summary>
public sealed record ListResponse<T>(IReadOnlyList<T> Items);
