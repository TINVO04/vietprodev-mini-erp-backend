using FluentValidation;
using VietProDev.MiniERP.Api.Features.SalesOrders.Dtos;

namespace VietProDev.MiniERP.Api.Features.SalesOrders.Validators;

public sealed class CreateSalesOrderRequestValidator
    : AbstractValidator<CreateSalesOrderRequest>
{
    private const int MaximumItemCount = 100;

    public CreateSalesOrderRequestValidator()
    {
        RuleFor(request => request.CustomerId)
            .NotEmpty()
            .WithMessage("Sales order customer is required.");

        RuleFor(request => request.Items)
            .NotNull()
            .WithMessage("Sales order items are required.")
            .Must(items => items is { Count: > 0 })
            .WithMessage("Sales order must contain at least one item.")
            .Must(items => items is null || items.Count <= MaximumItemCount)
            .WithMessage($"Sales order must not contain more than {MaximumItemCount} items.");

        When(request => request.Items is { Count: > 0 and <= MaximumItemCount }, () =>
        {
            RuleForEach(request => request.Items!)
                .NotNull()
                .WithMessage("Sales order item is required.")
                .SetValidator(new CreateSalesOrderItemRequestValidator());

            RuleFor(request => request.Items!)
                .Must(HaveUniqueProducts)
                .WithMessage("Each product may appear only once in a sales order.");
        });
    }

    private static bool HaveUniqueProducts(
        IReadOnlyList<CreateSalesOrderItemRequest> items)
    {
        var nonNullItems = items
            .Where(item => item is not null)
            .ToArray();

        return nonNullItems
            .Select(item => item.ProductId)
            .Distinct()
            .Count() == nonNullItems.Length;
    }
}
