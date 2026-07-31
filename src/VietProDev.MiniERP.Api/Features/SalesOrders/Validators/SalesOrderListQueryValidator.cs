using FluentValidation;
using VietProDev.MiniERP.Api.Common.Pagination;
using VietProDev.MiniERP.Api.Features.SalesOrders.Dtos;

namespace VietProDev.MiniERP.Api.Features.SalesOrders.Validators;

public sealed class SalesOrderListQueryValidator : PaginatedQueryValidator<SalesOrderListQuery>
{
    public SalesOrderListQueryValidator()
    {
        RuleFor(query => query.Status)
            .IsInEnum()
            .When(query => query.Status.HasValue)
            .WithMessage("Sales order status is invalid.");

        RuleFor(query => query.ToDate)
            .GreaterThanOrEqualTo(query => query.FromDate)
            .When(query => query.FromDate.HasValue && query.ToDate.HasValue)
            .WithMessage("To date must be greater than or equal to from date.");
    }
}
