using VietProDev.MiniERP.Api.Features.Products.Dtos;
using VietProDev.MiniERP.Api.Features.Products.Validators;

namespace VietProDev.MiniERP.Api.Tests;

public sealed class ProductValidationTests
{
    [Fact]
    public async Task CreateProduct_WhitespaceNameAndSku_IsInvalid()
    {
        var validator = new CreateProductRequestValidator();
        var request = CreateRequest(name: "   ", sku: "   ");

        var result = await validator.ValidateAsync(request);

        Assert.Contains(result.Errors, error => error.PropertyName == nameof(request.Name));
        Assert.Contains(result.Errors, error => error.PropertyName == nameof(request.Sku));
    }

    [Fact]
    public async Task CreateProduct_NegativePrices_AreInvalid()
    {
        var validator = new CreateProductRequestValidator();
        var request = CreateRequest(costPrice: -1, sellingPrice: -2);

        var result = await validator.ValidateAsync(request);

        Assert.Contains(result.Errors, error => error.PropertyName == nameof(request.CostPrice));
        Assert.Contains(result.Errors, error => error.PropertyName == nameof(request.SellingPrice));
    }

    [Fact]
    public async Task CreateProduct_EmptyCategoryAndUnit_AreInvalid()
    {
        var validator = new CreateProductRequestValidator();
        var request = CreateRequest(categoryId: Guid.Empty, unitId: Guid.Empty);

        var result = await validator.ValidateAsync(request);

        Assert.Contains(result.Errors, error => error.PropertyName == nameof(request.CategoryId));
        Assert.Contains(result.Errors, error => error.PropertyName == nameof(request.UnitId));
    }

    [Fact]
    public async Task UpdateProduct_FieldsExceedMaximumLength_AreInvalid()
    {
        var validator = new UpdateProductRequestValidator();
        var request = new UpdateProductRequest(
            new string('n', 201),
            new string('s', 101),
            new string('d', 1001),
            0,
            0,
            Guid.NewGuid(),
            Guid.NewGuid());

        var result = await validator.ValidateAsync(request);

        Assert.Contains(result.Errors, error => error.PropertyName == nameof(request.Name));
        Assert.Contains(result.Errors, error => error.PropertyName == nameof(request.Sku));
        Assert.Contains(result.Errors, error => error.PropertyName == nameof(request.Description));
    }

    [Fact]
    public async Task CreateProduct_ValidRequest_IsValid()
    {
        var validator = new CreateProductRequestValidator();
        var request = CreateRequest();

        var result = await validator.ValidateAsync(request);

        Assert.True(result.IsValid);
    }

    private static CreateProductRequest CreateRequest(
        string name = "Laptop",
        string sku = "LAPTOP-001",
        decimal costPrice = 1000,
        decimal sellingPrice = 1200,
        Guid? categoryId = null,
        Guid? unitId = null) =>
        new(
            name,
            sku,
            "Product description",
            costPrice,
            sellingPrice,
            categoryId ?? Guid.NewGuid(),
            unitId ?? Guid.NewGuid());
}
