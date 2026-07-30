using System.Globalization;
using VietProDev.MiniERP.Api.Features.SalesOrders.Dtos;
using VietProDev.MiniERP.Api.Features.SalesOrders.Validators;

namespace VietProDev.MiniERP.Api.Tests;

public sealed class SalesOrderValidationTests
{
    [Fact]
    public async Task CreateSalesOrder_EmptyCustomer_IsInvalid()
    {
        var validator = new CreateSalesOrderRequestValidator();
        var request = CreateRequest(customerId: Guid.Empty);

        var result = await validator.ValidateAsync(request);

        Assert.Contains(result.Errors, error =>
            error.PropertyName == nameof(request.CustomerId));
    }

    [Fact]
    public async Task CreateSalesOrder_NullItems_IsInvalid()
    {
        var validator = new CreateSalesOrderRequestValidator();
        var request = new CreateSalesOrderRequest(Guid.NewGuid(), null);

        var result = await validator.ValidateAsync(request);

        Assert.Contains(result.Errors, error =>
            error.PropertyName == nameof(request.Items));
    }

    [Fact]
    public async Task CreateSalesOrder_NullItem_IsInvalidWithoutThrowing()
    {
        var validator = new CreateSalesOrderRequestValidator();
        IReadOnlyList<CreateSalesOrderItemRequest> items = [null!];
        var request = new CreateSalesOrderRequest(Guid.NewGuid(), items);

        var result = await validator.ValidateAsync(request);

        Assert.Contains(result.Errors, error =>
            error.PropertyName == $"{nameof(request.Items)}[0]");
    }

    [Fact]
    public async Task CreateSalesOrder_EmptyItems_IsInvalid()
    {
        var validator = new CreateSalesOrderRequestValidator();
        var request = new CreateSalesOrderRequest(
            Guid.NewGuid(),
            Array.Empty<CreateSalesOrderItemRequest>());

        var result = await validator.ValidateAsync(request);

        Assert.Contains(result.Errors, error =>
            error.PropertyName == nameof(request.Items));
    }

    [Fact]
    public async Task CreateSalesOrder_MoreThanMaximumItems_StopsAtCollectionValidation()
    {
        var validator = new CreateSalesOrderRequestValidator();
        var items = Enumerable.Range(0, 101)
            .Select(_ => CreateItem(productId: Guid.Empty, quantity: 0))
            .ToArray();
        var request = new CreateSalesOrderRequest(Guid.NewGuid(), items);

        var result = await validator.ValidateAsync(request);

        var error = Assert.Single(result.Errors);
        Assert.Equal(nameof(request.Items), error.PropertyName);
        Assert.Equal(
            "Sales order must not contain more than 100 items.",
            error.ErrorMessage);
    }

    [Fact]
    public async Task CreateSalesOrder_DuplicateProduct_IsInvalid()
    {
        var validator = new CreateSalesOrderRequestValidator();
        var productId = Guid.NewGuid();
        var request = new CreateSalesOrderRequest(
            Guid.NewGuid(),
            [CreateItem(productId: productId), CreateItem(productId: productId)]);

        var result = await validator.ValidateAsync(request);

        Assert.Contains(result.Errors, error =>
            error.PropertyName == nameof(request.Items));
    }

    [Fact]
    public async Task CreateSalesOrder_EmptyProduct_IsInvalid()
    {
        var validator = new CreateSalesOrderRequestValidator();
        var request = CreateRequest(item: CreateItem(productId: Guid.Empty));

        var result = await validator.ValidateAsync(request);

        Assert.Contains(result.Errors, error =>
            error.PropertyName.EndsWith(nameof(CreateSalesOrderItemRequest.ProductId)));
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("1.0001")]
    [InlineData("1000000000000000")]
    public async Task CreateSalesOrder_InvalidQuantity_IsRejected(string quantity)
    {
        var validator = new CreateSalesOrderRequestValidator();
        var request = CreateRequest(item: CreateItem(
            quantity: decimal.Parse(quantity, CultureInfo.InvariantCulture)));

        var result = await validator.ValidateAsync(request);

        Assert.Contains(result.Errors, error =>
            error.PropertyName.EndsWith(nameof(CreateSalesOrderItemRequest.Quantity)));
    }

    [Fact]
    public async Task CreateSalesOrder_MaximumQuantity_IsValid()
    {
        var validator = new CreateSalesOrderRequestValidator();
        var request = CreateRequest(item: CreateItem(
            quantity: 999_999_999_999_999.999m));

        var result = await validator.ValidateAsync(request);

        Assert.True(result.IsValid);
    }

    [Fact]
    public async Task CreateSalesOrder_ValidRequest_IsValid()
    {
        var validator = new CreateSalesOrderRequestValidator();
        var request = new CreateSalesOrderRequest(
            Guid.NewGuid(),
            [CreateItem(), CreateItem()]);

        var result = await validator.ValidateAsync(request);

        Assert.True(result.IsValid);
    }

    private static CreateSalesOrderRequest CreateRequest(
        Guid? customerId = null,
        CreateSalesOrderItemRequest? item = null) =>
        new(customerId ?? Guid.NewGuid(), [item ?? CreateItem()]);

    private static CreateSalesOrderItemRequest CreateItem(
        Guid? productId = null,
        decimal quantity = 10) =>
        new(productId ?? Guid.NewGuid(), quantity);
}
