using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using VietProDev.MiniERP.Api.Common.Exceptions;
using VietProDev.MiniERP.Api.Data;
using VietProDev.MiniERP.Api.Data.Entities;
using VietProDev.MiniERP.Api.Features.Customers;
using VietProDev.MiniERP.Api.Features.Customers.Dtos;
using VietProDev.MiniERP.Api.Features.Suppliers;
using VietProDev.MiniERP.Api.Features.Suppliers.Dtos;

namespace VietProDev.MiniERP.Api.Tests;

public sealed class SupplierServiceTests
{
    [Fact]
    public async Task CreateAsync_ValidRequest_CreatesSupplier()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var service = CreateService(dbContext);

        var result = await service.CreateAsync(
            new CreateSupplierRequest(
                "  Supplier One  ",
                "  Supplier@Example.COM  ",
                "  0911000001  ",
                "  Ha Noi  "));

        Assert.Equal("Supplier One", result.Name);
        Assert.Equal("supplier@example.com", result.Email);
        Assert.Equal("0911000001", result.Phone);
        Assert.Equal("Ha Noi", result.Address);
        Assert.True(result.IsActive);
        Assert.Equal(1, await dbContext.Suppliers.CountAsync());
    }

    [Fact]
    public async Task UpdateAsync_MixedCaseEmail_NormalizesEmailToLowercase()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var service = CreateService(dbContext);
        var supplier = await service.CreateAsync(
            new CreateSupplierRequest("Supplier One", null, "0911000009", null));

        var result = await service.UpdateAsync(
            supplier.Id,
            new UpdateSupplierRequest(
                "Supplier One",
                "  Updated.Supplier@Example.COM  ",
                supplier.Phone,
                null));

        Assert.Equal("updated.supplier@example.com", result.Email);
        Assert.Equal(
            "updated.supplier@example.com",
            (await dbContext.Suppliers.SingleAsync(item => item.Id == supplier.Id)).Email);
    }

    [Fact]
    public async Task CreateAsync_DuplicateSupplierPhone_ThrowsConflictException()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var service = CreateService(dbContext);
        const string phone = "0911000002";

        await service.CreateAsync(new CreateSupplierRequest("Supplier One", null, phone, null));

        var exception = await Assert.ThrowsAsync<ConflictException>(() =>
            service.CreateAsync(new CreateSupplierRequest("Supplier Two", null, phone, null)));

        Assert.Equal("Supplier phone already exists.", exception.Message);
    }

    [Fact]
    public async Task UpdateAsync_DuplicateSupplierPhone_ThrowsConflictException()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var service = CreateService(dbContext);
        var first = await service.CreateAsync(
            new CreateSupplierRequest("Supplier One", null, "0911000003", null));
        var second = await service.CreateAsync(
            new CreateSupplierRequest("Supplier Two", null, "0911000004", null));

        var exception = await Assert.ThrowsAsync<ConflictException>(() =>
            service.UpdateAsync(
                second.Id,
                new UpdateSupplierRequest("Supplier Two", null, first.Phone, null)));

        Assert.Equal("Supplier phone already exists.", exception.Message);
    }

    [Fact]
    public async Task CustomerAndSupplier_CanUseSamePhone()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var customerService = new CustomerService(
            dbContext,
            NullLogger<CustomerService>.Instance);
        var supplierService = CreateService(dbContext);
        const string sharedPhone = "0909999999";

        var customer = await customerService.CreateAsync(
            new CreateCustomerRequest("Customer One", null, sharedPhone, null));
        var supplier = await supplierService.CreateAsync(
            new CreateSupplierRequest("Supplier One", null, sharedPhone, null));

        Assert.Equal(sharedPhone, customer.Phone);
        Assert.Equal(sharedPhone, supplier.Phone);
    }

    [Fact]
    public async Task GetByIdAsync_MissingSupplier_ThrowsNotFoundException()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var service = CreateService(dbContext);

        await Assert.ThrowsAsync<NotFoundException>(() => service.GetByIdAsync(Guid.NewGuid()));
    }

    [Fact]
    public async Task DeleteAsync_SupplierReferencedByPurchaseOrder_ThrowsConflictAndKeepsSupplier()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var service = CreateService(dbContext);
        var supplier = await service.CreateAsync(
            new CreateSupplierRequest("Supplier One", null, "0911000005", null));
        var now = DateTimeOffset.UtcNow;

        dbContext.PurchaseOrders.Add(new PurchaseOrder
        {
            Id = Guid.NewGuid(),
            OrderNumber = "PO-TEST-001",
            SupplierId = supplier.Id,
            Status = PurchaseOrderStatus.Draft,
            TotalAmount = 0,
            OrderedAtUtc = now,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        });
        await dbContext.SaveChangesAsync();

        await Assert.ThrowsAsync<ConflictException>(() => service.DeleteAsync(supplier.Id));

        Assert.True(await dbContext.Suppliers.AnyAsync(item => item.Id == supplier.Id));
    }

    [Fact]
    public async Task DeleteAsync_UnreferencedSupplier_DeactivatesAndHidesSupplier()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var service = CreateService(dbContext);
        var supplier = await service.CreateAsync(
            new CreateSupplierRequest("Supplier One", null, "0911000006", null));

        await service.DeleteAsync(supplier.Id);

        var persistedSupplier = await dbContext.Suppliers
            .SingleAsync(item => item.Id == supplier.Id);
        Assert.False(persistedSupplier.IsActive);
        Assert.Equal(supplier.Phone, persistedSupplier.Phone);
        await Assert.ThrowsAsync<NotFoundException>(() => service.GetByIdAsync(supplier.Id));
        Assert.DoesNotContain(await service.GetAllAsync(), item => item.Id == supplier.Id);
    }

    [Fact]
    public async Task CreateAsync_PhoneOwnedByDeactivatedSupplier_ThrowsConflictException()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var service = CreateService(dbContext);
        const string phone = "0911000008";
        var supplier = await service.CreateAsync(
            new CreateSupplierRequest("Supplier One", null, phone, null));
        await service.DeleteAsync(supplier.Id);

        var exception = await Assert.ThrowsAsync<ConflictException>(() =>
            service.CreateAsync(new CreateSupplierRequest("Supplier Two", null, phone, null)));

        Assert.Equal("Supplier phone already exists.", exception.Message);
    }

    [Fact]
    public async Task UpdateAsync_DeactivatedSupplier_ThrowsNotFoundException()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var service = CreateService(dbContext);
        var supplier = await service.CreateAsync(
            new CreateSupplierRequest("Supplier One", null, "0911000007", null));
        await service.DeleteAsync(supplier.Id);

        await Assert.ThrowsAsync<NotFoundException>(() => service.UpdateAsync(
            supplier.Id,
            new UpdateSupplierRequest("Updated Supplier", null, supplier.Phone, null)));
    }

    private static SupplierService CreateService(AppDbContext dbContext) =>
        new(dbContext, NullLogger<SupplierService>.Instance);
}
