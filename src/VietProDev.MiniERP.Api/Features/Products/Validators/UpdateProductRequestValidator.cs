using FluentValidation;
using VietProDev.MiniERP.Api.Features.Products.Dtos;

namespace VietProDev.MiniERP.Api.Features.Products.Validators;

public sealed class UpdateProductRequestValidator : AbstractValidator<UpdateProductRequest>
{
    private const decimal MaximumPrice = 9_999_999_999_999_999.99m;

    public UpdateProductRequestValidator()
    {
        RuleFor(request => request.Name)
            .NotEmpty()
            .WithMessage("Product name is required.")
            .MaximumLength(200)
            .WithMessage("Product name must not exceed 200 characters.");

        RuleFor(request => request.Sku)
            .NotEmpty()
            .WithMessage("Product SKU is required.")
            .MaximumLength(100)
            .WithMessage("Product SKU must not exceed 100 characters.");

        RuleFor(request => request.Description)
            .MaximumLength(1000)
            .WithMessage("Product description must not exceed 1000 characters.");

        RuleFor(request => request.CostPrice)
            .GreaterThanOrEqualTo(0)
            .WithMessage("Product cost price must not be negative.")
            .PrecisionScale(18, 2, false)
            .WithMessage("Product cost price must have at most 16 integer digits and 2 decimal places.")
            .LessThanOrEqualTo(MaximumPrice)
            .WithMessage($"Product cost price must not exceed {MaximumPrice}.");

        RuleFor(request => request.SellingPrice)
            .GreaterThanOrEqualTo(0)
            .WithMessage("Product selling price must not be negative.")
            .PrecisionScale(18, 2, false)
            .WithMessage("Product selling price must have at most 16 integer digits and 2 decimal places.")
            .LessThanOrEqualTo(MaximumPrice)
            .WithMessage($"Product selling price must not exceed {MaximumPrice}.");

        RuleFor(request => request.CategoryId)
            .NotEmpty()
            .WithMessage("Product category is required.");

        RuleFor(request => request.UnitId)
            .NotEmpty()
            .WithMessage("Product unit is required.");
    }
}
