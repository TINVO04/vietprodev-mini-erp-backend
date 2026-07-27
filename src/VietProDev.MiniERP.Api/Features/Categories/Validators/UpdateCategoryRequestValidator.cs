using FluentValidation;
using VietProDev.MiniERP.Api.Features.Categories.Dtos;

namespace VietProDev.MiniERP.Api.Features.Categories.Validators;

public sealed class UpdateCategoryRequestValidator : AbstractValidator<UpdateCategoryRequest>
{
    public UpdateCategoryRequestValidator()
    {
        RuleFor(request => request.Name)
            .NotEmpty()
            .WithMessage("Category name is required.")
            .MaximumLength(150)
            .WithMessage("Category name must not exceed 150 characters.");

        RuleFor(request => request.Description)
            .MaximumLength(500)
            .WithMessage("Category description must not exceed 500 characters.");
    }
}
