using System.Globalization;
using VietProDev.MiniERP.Api.Features.Inventory.Dtos;
using VietProDev.MiniERP.Api.Features.Inventory.Validators;

namespace VietProDev.MiniERP.Api.Tests;

public sealed class InventoryValidationTests
{
    [Fact]
    public async Task InventoryMovement_ValidRequest_IsValid()
    {
        var validator = new InventoryMovementRequestValidator();
        var request = CreateRequest();

        var result = await validator.ValidateAsync(request);

        Assert.True(result.IsValid);
    }

    [Fact]
    public async Task InventoryMovement_EmptyProductId_IsInvalid()
    {
        var validator = new InventoryMovementRequestValidator();
        var request = CreateRequest(productId: Guid.Empty);

        var result = await validator.ValidateAsync(request);

        Assert.Contains(result.Errors, error => error.PropertyName == nameof(request.ProductId));
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    public async Task InventoryMovement_NonPositiveQuantity_IsInvalid(string quantityText)
    {
        var validator = new InventoryMovementRequestValidator();
        var request = CreateRequest(quantity: decimal.Parse(quantityText));

        var result = await validator.ValidateAsync(request);

        Assert.Contains(result.Errors, error => error.PropertyName == nameof(request.Quantity));
    }

    [Theory]
    [InlineData("1.2345")]
    [InlineData("1000000000000000")]
    public async Task InventoryMovement_QuantityOutsideNumeric18Scale3_IsInvalid(
        string quantityText)
    {
        var validator = new InventoryMovementRequestValidator();
        var request = CreateRequest(
            quantity: decimal.Parse(quantityText, CultureInfo.InvariantCulture));

        var result = await validator.ValidateAsync(request);

        Assert.Contains(result.Errors, error => error.PropertyName == nameof(request.Quantity));
    }

    [Fact]
    public async Task InventoryMovement_MaximumNumeric18Scale3Quantity_IsValid()
    {
        var validator = new InventoryMovementRequestValidator();
        var request = CreateRequest(quantity: 999_999_999_999_999.999m);

        var result = await validator.ValidateAsync(request);

        Assert.True(result.IsValid);
    }

    [Fact]
    public async Task InventoryMovement_WhitespaceReason_IsInvalid()
    {
        var validator = new InventoryMovementRequestValidator();
        var request = CreateRequest(reason: "   ");

        var result = await validator.ValidateAsync(request);

        Assert.Contains(result.Errors, error => error.PropertyName == nameof(request.Reason));
    }

    [Fact]
    public async Task InventoryMovement_ReasonExceedsMaximumLength_IsInvalid()
    {
        var validator = new InventoryMovementRequestValidator();
        var request = CreateRequest(reason: new string('r', 501));

        var result = await validator.ValidateAsync(request);

        Assert.Contains(result.Errors, error => error.PropertyName == nameof(request.Reason));
    }

    private static InventoryMovementRequest CreateRequest(
        Guid? productId = null,
        decimal quantity = 10.500m,
        string reason = "Opening inventory balance") =>
        new(
            productId ?? Guid.NewGuid(),
            quantity,
            reason);
}
