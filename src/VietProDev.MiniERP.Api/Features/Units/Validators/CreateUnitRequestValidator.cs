using FluentValidation;
using VietProDev.MiniERP.Api.Features.Units.Dtos;

namespace VietProDev.MiniERP.Api.Features.Units.Validators;

public sealed class CreateUnitRequestValidator : AbstractValidator<CreateUnitRequest>
{
    public CreateUnitRequestValidator()
    {
        RuleFor(request => request.Name)
            .NotEmpty()
            .WithMessage("Unit name is required.")
            .MaximumLength(100)
            .WithMessage("Unit name must not exceed 100 characters.");

        RuleFor(request => request.Symbol)
            .MaximumLength(20)
            .WithMessage("Unit symbol must not exceed 20 characters.");
    }
}
