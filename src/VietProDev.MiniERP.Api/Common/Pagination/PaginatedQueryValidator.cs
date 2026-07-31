using FluentValidation;

namespace VietProDev.MiniERP.Api.Common.Pagination;

public abstract class PaginatedQueryValidator<TQuery> : AbstractValidator<TQuery>
    where TQuery : IPaginatedQuery
{
    protected PaginatedQueryValidator()
    {
        RuleFor(query => query.Page)
            .GreaterThanOrEqualTo(1)
            .WithMessage("Page must be greater than or equal to 1.");

        RuleFor(query => query.Limit)
            .InclusiveBetween(1, IPaginatedQuery.MaximumLimit)
            .WithMessage($"Limit must be between 1 and {IPaginatedQuery.MaximumLimit}.");
    }
}
