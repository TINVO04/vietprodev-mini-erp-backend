using FluentValidation;
using VietProDev.MiniERP.Api.Features.PurchaseOrders.Dtos;

namespace VietProDev.MiniERP.Api.Features.PurchaseOrders.Validators;

public sealed class CreatePurchaseOrderRequestValidator
    : AbstractValidator<CreatePurchaseOrderRequest>
{
    private const int MaximumItemCount = 100;

    public CreatePurchaseOrderRequestValidator()
    {
        RuleFor(request => request.SupplierId)
            .NotEmpty()
            .WithMessage("Purchase order supplier is required.");

        RuleFor(request => request.Items)
            .NotNull()
            .WithMessage("Purchase order items are required.")
            .Must(items => items is { Count: > 0 })
            .WithMessage("Purchase order must contain at least one item.")
            .Must(items => items is null || items.Count <= MaximumItemCount)
            .WithMessage($"Purchase order must not contain more than {MaximumItemCount} items.");

        When(request => request.Items is not null, () =>
        {
            RuleForEach(request => request.Items!)
                .NotNull()
                .WithMessage("Purchase order item is required.")
                .SetValidator(new CreatePurchaseOrderItemRequestValidator());

            RuleFor(request => request.Items!)
                .Must(HaveUniqueProducts)
                .WithMessage("Each product may appear only once in a purchase order.");
        });
    }

    private static bool HaveUniqueProducts(
        IReadOnlyList<CreatePurchaseOrderItemRequest> items)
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
