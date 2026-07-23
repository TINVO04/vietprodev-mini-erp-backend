using System.Linq.Expressions;
using FluentValidation;

namespace VietProDev.MiniERP.Api.Features.Customers.Validation;

internal static class CustomerValidationRules
{
    public static void Apply<T>(
        AbstractValidator<T> validator,
        Expression<Func<T, string>> nameExpression,
        Expression<Func<T, string?>> emailExpression,
        Expression<Func<T, string?>> phoneExpression,
        Expression<Func<T, string?>> addressExpression)
    {
        var emailAccessor = emailExpression.Compile();

        validator.RuleFor(nameExpression)
            .NotEmpty()
            .WithMessage("Customer name is required.")
            .MaximumLength(200)
            .WithMessage("Customer name must not exceed 200 characters.");

        validator.RuleFor(emailExpression)
            .MaximumLength(255)
            .WithMessage("Customer email must not exceed 255 characters.")
            .EmailAddress()
            .When(request => !string.IsNullOrWhiteSpace(emailAccessor(request)))
            .WithMessage("Customer email is not valid.");

        validator.RuleFor(phoneExpression)
            .MaximumLength(30)
            .WithMessage("Customer phone must not exceed 30 characters.");

        validator.RuleFor(addressExpression)
            .MaximumLength(500)
            .WithMessage("Customer address must not exceed 500 characters.");
    }
}
