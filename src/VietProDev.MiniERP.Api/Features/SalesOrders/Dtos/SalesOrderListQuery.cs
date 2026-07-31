using VietProDev.MiniERP.Api.Common.Pagination;
using VietProDev.MiniERP.Api.Data.Entities;

namespace VietProDev.MiniERP.Api.Features.SalesOrders.Dtos;

public sealed record SalesOrderListQuery(
    SalesOrderStatus? Status = null,
    DateTimeOffset? FromDate = null,
    DateTimeOffset? ToDate = null,
    int Page = IPaginatedQuery.DefaultPage,
    int Limit = IPaginatedQuery.DefaultLimit) : IPaginatedQuery;
