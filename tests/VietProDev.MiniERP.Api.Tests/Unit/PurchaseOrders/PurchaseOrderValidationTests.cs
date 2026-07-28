using System.Globalization;
using VietProDev.MiniERP.Api.Features.PurchaseOrders.Dtos;
using VietProDev.MiniERP.Api.Features.PurchaseOrders.Validators;

namespace VietProDev.MiniERP.Api.Tests;

public sealed class PurchaseOrderValidationTests
{
    [Fact]
    public async Task CreatePurchaseOrder_EmptySupplier_IsInvalid()
    {
        var validator = new CreatePurchaseOrderRequestValidator();
        var request = CreateRequest(supplierId: Guid.Empty);

        var result = await validator.ValidateAsync(request);

        Assert.Contains(result.Errors, error =>
            error.PropertyName == nameof(request.SupplierId));
    }

    [Fact]
    public async Task CreatePurchaseOrder_NullItems_IsInvalid()
    {
        var validator = new CreatePurchaseOrderRequestValidator();
        var request = new CreatePurchaseOrderRequest(Guid.NewGuid(), null);

        var result = await validator.ValidateAsync(request);

        Assert.Contains(result.Errors, error =>
            error.PropertyName == nameof(request.Items));
    }

    [Fact]
    public async Task CreatePurchaseOrder_NullItem_IsInvalidWithoutThrowing()
    {
        var validator = new CreatePurchaseOrderRequestValidator();
        IReadOnlyList<CreatePurchaseOrderItemRequest> items = [null!];
        var request = new CreatePurchaseOrderRequest(Guid.NewGuid(), items);

        var result = await validator.ValidateAsync(request);

        Assert.Contains(result.Errors, error =>
            error.PropertyName == $"{nameof(request.Items)}[0]");
    }

    [Fact]
    public async Task CreatePurchaseOrder_EmptyItems_IsInvalid()
    {
        var validator = new CreatePurchaseOrderRequestValidator();
        var request = new CreatePurchaseOrderRequest(
            Guid.NewGuid(),
            Array.Empty<CreatePurchaseOrderItemRequest>());

        var result = await validator.ValidateAsync(request);

        Assert.Contains(result.Errors, error =>
            error.PropertyName == nameof(request.Items));
    }

    [Fact]
    public async Task CreatePurchaseOrder_MoreThanMaximumItems_IsInvalid()
    {
        var validator = new CreatePurchaseOrderRequestValidator();
        var items = Enumerable.Range(0, 101)
            .Select(_ => CreateItem())
            .ToArray();
        var request = new CreatePurchaseOrderRequest(Guid.NewGuid(), items);

        var result = await validator.ValidateAsync(request);

        Assert.Contains(result.Errors, error =>
            error.PropertyName == nameof(request.Items));
    }

    [Fact]
    public async Task CreatePurchaseOrder_DuplicateProduct_IsInvalid()
    {
        var validator = new CreatePurchaseOrderRequestValidator();
        var productId = Guid.NewGuid();
        var request = new CreatePurchaseOrderRequest(
            Guid.NewGuid(),
            [CreateItem(productId: productId), CreateItem(productId: productId)]);

        var result = await validator.ValidateAsync(request);

        Assert.Contains(result.Errors, error =>
            error.PropertyName == nameof(request.Items));
    }

    [Fact]
    public async Task CreatePurchaseOrder_EmptyProduct_IsInvalid()
    {
        var validator = new CreatePurchaseOrderRequestValidator();
        var request = CreateRequest(item: CreateItem(productId: Guid.Empty));

        var result = await validator.ValidateAsync(request);

        Assert.Contains(result.Errors, error =>
            error.PropertyName.EndsWith(nameof(CreatePurchaseOrderItemRequest.ProductId)));
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("1.0001")]
    [InlineData("1000000000000000")]
    public async Task CreatePurchaseOrder_InvalidQuantity_IsRejected(string quantity)
    {
        var validator = new CreatePurchaseOrderRequestValidator();
        var request = CreateRequest(item: CreateItem(
            quantity: decimal.Parse(quantity, CultureInfo.InvariantCulture)));

        var result = await validator.ValidateAsync(request);

        Assert.Contains(result.Errors, error =>
            error.PropertyName.EndsWith(nameof(CreatePurchaseOrderItemRequest.Quantity)));
    }

    [Theory]
    [InlineData("-0.01")]
    [InlineData("1.001")]
    [InlineData("10000000000000000")]
    public async Task CreatePurchaseOrder_InvalidUnitPrice_IsRejected(string unitPrice)
    {
        var validator = new CreatePurchaseOrderRequestValidator();
        var request = CreateRequest(item: CreateItem(
            unitPrice: decimal.Parse(unitPrice, CultureInfo.InvariantCulture)));

        var result = await validator.ValidateAsync(request);

        Assert.Contains(result.Errors, error =>
            error.PropertyName.EndsWith(nameof(CreatePurchaseOrderItemRequest.UnitPrice)));
    }

    [Fact]
    public async Task CreatePurchaseOrder_MaximumNumericValues_IsValid()
    {
        var validator = new CreatePurchaseOrderRequestValidator();
        var request = CreateRequest(item: CreateItem(
            quantity: 999_999_999_999_999.999m,
            unitPrice: 9_999_999_999_999_999.99m));

        var result = await validator.ValidateAsync(request);

        Assert.True(result.IsValid);
    }

    [Fact]
    public async Task CreatePurchaseOrder_ValidRequest_IsValid()
    {
        var validator = new CreatePurchaseOrderRequestValidator();
        var request = new CreatePurchaseOrderRequest(
            Guid.NewGuid(),
            [CreateItem(), CreateItem()]);

        var result = await validator.ValidateAsync(request);

        Assert.True(result.IsValid);
    }

    private static CreatePurchaseOrderRequest CreateRequest(
        Guid? supplierId = null,
        CreatePurchaseOrderItemRequest? item = null) =>
        new(supplierId ?? Guid.NewGuid(), [item ?? CreateItem()]);

    private static CreatePurchaseOrderItemRequest CreateItem(
        Guid? productId = null,
        decimal quantity = 10,
        decimal unitPrice = 125_000) =>
        new(productId ?? Guid.NewGuid(), quantity, unitPrice);
}
