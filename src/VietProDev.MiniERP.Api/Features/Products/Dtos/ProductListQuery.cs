using VietProDev.MiniERP.Api.Common.Pagination;

namespace VietProDev.MiniERP.Api.Features.Products.Dtos;

public sealed record ProductListQuery(
    string? Search = null,
    Guid? CategoryId = null,
    int Page = IPaginatedQuery.DefaultPage,
    int Limit = IPaginatedQuery.DefaultLimit) : IPaginatedQuery;
