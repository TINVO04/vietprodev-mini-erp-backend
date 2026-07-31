using VietProDev.MiniERP.Api.Common.Pagination;
using VietProDev.MiniERP.Api.Data.Entities;

namespace VietProDev.MiniERP.Api.Features.PurchaseOrders.Dtos;

public sealed record PurchaseOrderListQuery(
    PurchaseOrderStatus? Status = null,
    DateTimeOffset? FromDate = null,
    DateTimeOffset? ToDate = null,
    int Page = IPaginatedQuery.DefaultPage,
    int Limit = IPaginatedQuery.DefaultLimit) : IPaginatedQuery;
