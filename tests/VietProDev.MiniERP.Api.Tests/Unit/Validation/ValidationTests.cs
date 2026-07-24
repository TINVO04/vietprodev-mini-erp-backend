using VietProDev.MiniERP.Api.Features.Categories.Dtos;
using VietProDev.MiniERP.Api.Features.Categories.Validators;
using VietProDev.MiniERP.Api.Features.Customers.Dtos;
using VietProDev.MiniERP.Api.Features.Customers.Validators;
using VietProDev.MiniERP.Api.Features.Suppliers.Dtos;
using VietProDev.MiniERP.Api.Features.Suppliers.Validators;
using VietProDev.MiniERP.Api.Features.Units.Dtos;
using VietProDev.MiniERP.Api.Features.Units.Validators;

namespace VietProDev.MiniERP.Api.Tests;

public sealed class ValidationTests
{
    [Fact]
    public async Task CreateUnit_WhitespaceName_IsInvalid()
    {
        var validator = new CreateUnitRequestValidator();
        var request = new CreateUnitRequest("   ", null);

        var result = await validator.ValidateAsync(request);

        Assert.Contains(result.Errors, error => error.PropertyName == nameof(request.Name));
    }

    [Fact]
    public async Task UpdateUnit_SymbolExceedsMaximumLength_IsInvalid()
    {
        var validator = new UpdateUnitRequestValidator();
        var request = new UpdateUnitRequest("Piece", new string('x', 21));

        var result = await validator.ValidateAsync(request);

        Assert.Contains(result.Errors, error => error.PropertyName == nameof(request.Symbol));
    }

    [Fact]
    public async Task CreateCategory_WhitespaceName_IsInvalid()
    {
        var validator = new CreateCategoryRequestValidator();
        var request = new CreateCategoryRequest("   ", null);

        var result = await validator.ValidateAsync(request);

        Assert.Contains(result.Errors, error => error.PropertyName == nameof(request.Name));
    }

    [Fact]
    public async Task UpdateCategory_DescriptionExceedsMaximumLength_IsInvalid()
    {
        var validator = new UpdateCategoryRequestValidator();
        var request = new UpdateCategoryRequest("Category", new string('x', 501));

        var result = await validator.ValidateAsync(request);

        Assert.Contains(result.Errors, error => error.PropertyName == nameof(request.Description));
    }

    [Fact]
    public async Task CreateCustomer_WhitespaceName_IsInvalid()
    {
        var validator = new CreateCustomerRequestValidator();
        var request = new CreateCustomerRequest("   ", null, null, null);

        var result = await validator.ValidateAsync(request);

        Assert.Contains(result.Errors, error => error.PropertyName == nameof(request.Name));
    }

    [Fact]
    public async Task UpdateCustomer_InvalidEmail_IsInvalid()
    {
        var validator = new UpdateCustomerRequestValidator();
        var request = new UpdateCustomerRequest("Customer", "invalid-email", null, null);

        var result = await validator.ValidateAsync(request);

        Assert.Contains(result.Errors, error => error.PropertyName == nameof(request.Email));
    }

    [Fact]
    public async Task CreateSupplier_WhitespaceName_IsInvalid()
    {
        var validator = new CreateSupplierRequestValidator();
        var request = new CreateSupplierRequest("   ", null, null, null);

        var result = await validator.ValidateAsync(request);

        Assert.Contains(result.Errors, error => error.PropertyName == nameof(request.Name));
    }

    [Fact]
    public async Task UpdateSupplier_InvalidEmail_IsInvalid()
    {
        var validator = new UpdateSupplierRequestValidator();
        var request = new UpdateSupplierRequest("Supplier", "invalid-email", null, null);

        var result = await validator.ValidateAsync(request);

        Assert.Contains(result.Errors, error => error.PropertyName == nameof(request.Email));
    }
}
