using FluentValidation;
using VietProDev.MiniERP.Api.Features.Products.Dtos;

namespace VietProDev.MiniERP.Api.Features.Products.Validators;

public sealed class UpdateProductRequestValidator : AbstractValidator<UpdateProductRequest>
{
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
            .WithMessage("Product cost price must not be negative.");

        RuleFor(request => request.SellingPrice)
            .GreaterThanOrEqualTo(0)
            .WithMessage("Product selling price must not be negative.");

        RuleFor(request => request.CategoryId)
            .NotEmpty()
            .WithMessage("Product category is required.");

        RuleFor(request => request.UnitId)
            .NotEmpty()
            .WithMessage("Product unit is required.");
    }
}
