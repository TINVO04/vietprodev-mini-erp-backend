using FluentValidation;
using VietProDev.MiniERP.Api.Features.Inventory.Dtos;

namespace VietProDev.MiniERP.Api.Features.Inventory.Validators;

public sealed class InventoryMovementRequestValidator : AbstractValidator<InventoryMovementRequest>
{
    private const decimal MaximumQuantity = 999_999_999_999_999.999m;

    public InventoryMovementRequestValidator()
    {
        RuleFor(request => request.ProductId)
            .NotEmpty()
            .WithMessage("Inventory product is required.");

        RuleFor(request => request.Quantity)
            .GreaterThan(0)
            .WithMessage("Inventory quantity must be greater than zero.")
            .Must(HaveAtMostThreeDecimalPlaces)
            .WithMessage("Inventory quantity must not have more than 3 decimal places.")
            .PrecisionScale(18, 3, false)
            .WithMessage("Inventory quantity must have at most 15 integer digits and 3 decimal places.")
            .LessThanOrEqualTo(MaximumQuantity)
            .WithMessage($"Inventory quantity must not exceed {MaximumQuantity}.");

        RuleFor(request => request.Reason)
            .NotEmpty()
            .WithMessage("Inventory transaction reason is required.")
            .MaximumLength(500)
            .WithMessage("Inventory transaction reason must not exceed 500 characters.");
    }

    private static bool HaveAtMostThreeDecimalPlaces(decimal quantity) =>
        decimal.Round(quantity, 3) == quantity;
}
