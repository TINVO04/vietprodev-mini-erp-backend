using FluentValidation;
using VietProDev.MiniERP.Api.Features.Users.Dtos;

namespace VietProDev.MiniERP.Api.Features.Users.Validators;

public sealed class AssignRoleRequestValidator : AbstractValidator<AssignRoleRequest>
{
    public AssignRoleRequestValidator()
    {
        RuleFor(request => request.RoleId)
            .NotEmpty();
    }
}
