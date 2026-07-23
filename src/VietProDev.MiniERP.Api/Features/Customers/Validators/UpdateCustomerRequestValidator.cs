using FluentValidation;
using VietProDev.MiniERP.Api.Features.Customers.Dtos;

namespace VietProDev.MiniERP.Api.Features.Customers.Validators;

public sealed class UpdateCustomerRequestValidator : AbstractValidator<UpdateCustomerRequest>
{
    public UpdateCustomerRequestValidator()
    {
        RuleFor(request => request.Name)
            .NotEmpty()
            .WithMessage("Customer name is required.")
            .MaximumLength(200)
            .WithMessage("Customer name must not exceed 200 characters.");

        RuleFor(request => request.Email)
            .MaximumLength(255)
            .WithMessage("Customer email must not exceed 255 characters.")
            .EmailAddress()
            .When(request => !string.IsNullOrWhiteSpace(request.Email))
            .WithMessage("Customer email is not valid.");

        RuleFor(request => request.Phone)
            .MaximumLength(30)
            .WithMessage("Customer phone must not exceed 30 characters.");

        RuleFor(request => request.Address)
            .MaximumLength(500)
            .WithMessage("Customer address must not exceed 500 characters.");
    }
}
