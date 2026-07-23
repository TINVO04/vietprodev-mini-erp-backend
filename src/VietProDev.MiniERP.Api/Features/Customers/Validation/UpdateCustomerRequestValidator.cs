using FluentValidation;
using VietProDev.MiniERP.Api.Features.Customers.Contracts;

namespace VietProDev.MiniERP.Api.Features.Customers.Validation;

public sealed class UpdateCustomerRequestValidator : AbstractValidator<UpdateCustomerRequest>
{
    public UpdateCustomerRequestValidator()
    {
        CustomerValidationRules.Apply(
            this,
            request => request.Name,
            request => request.Email,
            request => request.Phone,
            request => request.Address);
    }
}
