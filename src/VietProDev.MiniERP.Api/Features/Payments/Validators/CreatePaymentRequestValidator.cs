using FluentValidation;
using VietProDev.MiniERP.Api.Features.Payments.Dtos;

namespace VietProDev.MiniERP.Api.Features.Payments.Validators;

public sealed class CreatePaymentRequestValidator : AbstractValidator<CreatePaymentRequest>
{
    public CreatePaymentRequestValidator()
    {
        RuleFor(request => request.Amount)
            .GreaterThan(0)
            .WithMessage("Payment amount must be greater than zero.")
            .PrecisionScale(18, 2, false)
            .WithMessage("Payment amount must have at most 16 integer digits and 2 decimal places.");

        RuleFor(request => request.Method)
            .IsInEnum()
            .WithMessage("Payment method is invalid.");

        RuleFor(request => request.ReferenceNumber)
            .MaximumLength(100)
            .WithMessage("Payment reference number must not exceed 100 characters.");

        RuleFor(request => request.Note)
            .MaximumLength(500)
            .WithMessage("Payment note must not exceed 500 characters.");
    }
}
