using FluentValidation;
using VietProDev.MiniERP.Api.Features.SalesOrders.Dtos;

namespace VietProDev.MiniERP.Api.Features.SalesOrders.Validators;

public sealed class CreateSalesOrderItemRequestValidator
    : AbstractValidator<CreateSalesOrderItemRequest>
{
    private const decimal MaximumQuantity = 999_999_999_999_999.999m;

    public CreateSalesOrderItemRequestValidator()
    {
        RuleFor(request => request.ProductId)
            .NotEmpty()
            .WithMessage("Sales order product is required.");

        RuleFor(request => request.Quantity)
            .GreaterThan(0)
            .WithMessage("Sales order item quantity must be greater than zero.")
            .PrecisionScale(18, 3, false)
            .WithMessage("Sales order item quantity must have at most 15 integer digits and 3 decimal places.")
            .LessThanOrEqualTo(MaximumQuantity)
            .WithMessage($"Sales order item quantity must not exceed {MaximumQuantity}.");
    }
}
