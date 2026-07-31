using VietProDev.MiniERP.Api.Common.Pagination;

namespace VietProDev.MiniERP.Api.Features.Customers.Dtos;

public sealed record CustomerListQuery(
    string? Search = null,
    int Page = IPaginatedQuery.DefaultPage,
    int Limit = IPaginatedQuery.DefaultLimit) : IPaginatedQuery;
