namespace VietProDev.MiniERP.Api.Common.Pagination;

public sealed record PaginatedResponse<T>(
    IReadOnlyList<T> Items,
    int Page,
    int Limit,
    int TotalItems,
    int TotalPages,
    bool HasPreviousPage,
    bool HasNextPage)
{
    public static PaginatedResponse<T> Create(
        IReadOnlyList<T> items,
        int page,
        int limit,
        int totalItems)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentOutOfRangeException.ThrowIfLessThan(page, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(limit, 1);
        ArgumentOutOfRangeException.ThrowIfNegative(totalItems);

        var totalPages = totalItems == 0
            ? 0
            : (int)Math.Ceiling(totalItems / (double)limit);

        return new PaginatedResponse<T>(
            items,
            page,
            limit,
            totalItems,
            totalPages,
            page > 1,
            page < totalPages);
    }
}
