using FluentValidation;
using VietProDev.MiniERP.Api.Common.Pagination;
using VietProDev.MiniERP.Api.Features.PurchaseOrders.Dtos;

namespace VietProDev.MiniERP.Api.Features.PurchaseOrders.Validators;

public sealed class PurchaseOrderListQueryValidator : PaginatedQueryValidator<PurchaseOrderListQuery>
{
    public PurchaseOrderListQueryValidator()
    {
        RuleFor(query => query.Status)
            .IsInEnum()
            .When(query => query.Status.HasValue)
            .WithMessage("Purchase order status is invalid.");

        RuleFor(query => query.ToDate)
            .GreaterThanOrEqualTo(query => query.FromDate)
            .When(query => query.FromDate.HasValue && query.ToDate.HasValue)
            .WithMessage("To date must be greater than or equal to from date.");
    }
}
