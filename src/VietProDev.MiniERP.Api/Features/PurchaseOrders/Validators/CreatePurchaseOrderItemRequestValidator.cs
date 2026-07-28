using FluentValidation;
using VietProDev.MiniERP.Api.Features.PurchaseOrders.Dtos;

namespace VietProDev.MiniERP.Api.Features.PurchaseOrders.Validators;

public sealed class CreatePurchaseOrderItemRequestValidator
    : AbstractValidator<CreatePurchaseOrderItemRequest>
{
    private const decimal MaximumQuantity = 999_999_999_999_999.999m;
    private const decimal MaximumUnitPrice = 9_999_999_999_999_999.99m;

    public CreatePurchaseOrderItemRequestValidator()
    {
        RuleFor(request => request.ProductId)
            .NotEmpty()
            .WithMessage("Purchase order product is required.");

        RuleFor(request => request.Quantity)
            .GreaterThan(0)
            .WithMessage("Purchase order item quantity must be greater than zero.")
            .PrecisionScale(18, 3, false)
            .WithMessage("Purchase order item quantity must have at most 15 integer digits and 3 decimal places.")
            .LessThanOrEqualTo(MaximumQuantity)
            .WithMessage($"Purchase order item quantity must not exceed {MaximumQuantity}.");

        RuleFor(request => request.UnitPrice)
            .GreaterThanOrEqualTo(0)
            .WithMessage("Purchase order item unit price must not be negative.")
            .PrecisionScale(18, 2, false)
            .WithMessage("Purchase order item unit price must have at most 16 integer digits and 2 decimal places.")
            .LessThanOrEqualTo(MaximumUnitPrice)
            .WithMessage($"Purchase order item unit price must not exceed {MaximumUnitPrice}.");
    }
}
