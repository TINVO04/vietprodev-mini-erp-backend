using FluentValidation;
using VietProDev.MiniERP.Api.Features.Reports.Dtos;

namespace VietProDev.MiniERP.Api.Features.Reports.Validators;

public sealed class RevenueReportQueryValidator : AbstractValidator<RevenueReportQuery>
{
    public const int MaximumRangeDays = 366;

    public RevenueReportQueryValidator()
    {
        RuleFor(query => query.FromDate)
            .NotEqual(default(DateOnly))
            .WithMessage("From date is required.");

        RuleFor(query => query.ToDate)
            .NotEqual(default(DateOnly))
            .WithMessage("To date is required.");

        RuleFor(query => query.ToDate)
            .LessThan(DateOnly.MaxValue)
            .When(query => query.ToDate != default)
            .WithMessage("To date must be earlier than the maximum supported date.");

        RuleFor(query => query.ToDate)
            .GreaterThanOrEqualTo(query => query.FromDate)
            .When(query =>
                query.FromDate != default &&
                query.ToDate != default)
            .WithMessage("To date must be greater than or equal to from date.");

        RuleFor(query => query.ToDate)
            .Must((query, toDate) =>
                query.FromDate == default ||
                toDate == default ||
                toDate < query.FromDate ||
                toDate.DayNumber - query.FromDate.DayNumber + 1 <= MaximumRangeDays)
            .WithMessage($"Revenue report date range cannot exceed {MaximumRangeDays} days.");
    }
}
