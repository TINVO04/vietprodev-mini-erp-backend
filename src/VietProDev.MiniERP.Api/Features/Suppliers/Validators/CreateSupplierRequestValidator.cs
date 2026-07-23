using FluentValidation;
using VietProDev.MiniERP.Api.Features.Suppliers.Dtos;

namespace VietProDev.MiniERP.Api.Features.Suppliers.Validators;

public sealed class CreateSupplierRequestValidator : AbstractValidator<CreateSupplierRequest>
{
    public CreateSupplierRequestValidator()
    {
        RuleFor(request => request.Name)
            .NotEmpty()
            .WithMessage("Supplier name is required.")
            .MaximumLength(200)
            .WithMessage("Supplier name must not exceed 200 characters.");

        RuleFor(request => request.Email)
            .MaximumLength(255)
            .WithMessage("Supplier email must not exceed 255 characters.")
            .EmailAddress()
            .When(request => !string.IsNullOrWhiteSpace(request.Email))
            .WithMessage("Supplier email is not valid.");

        RuleFor(request => request.Phone)
            .MaximumLength(30)
            .WithMessage("Supplier phone must not exceed 30 characters.");

        RuleFor(request => request.Address)
            .MaximumLength(500)
            .WithMessage("Supplier address must not exceed 500 characters.");
    }
}
