namespace VietProDev.MiniERP.Api.Common.Pagination;

public interface IPaginatedQuery
{
    public const int DefaultPage = 1;
    public const int DefaultLimit = 20;
    public const int MaximumLimit = 100;

    int Page { get; }

    int Limit { get; }
}
