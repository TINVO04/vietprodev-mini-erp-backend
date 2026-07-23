using Microsoft.EntityFrameworkCore;
using VietProDev.MiniERP.Api.Common.Exceptions;
using VietProDev.MiniERP.Api.Data.Entities;
using VietProDev.MiniERP.Api.Features.Customers;
using VietProDev.MiniERP.Api.Features.Customers.Dtos;

namespace VietProDev.MiniERP.Api.Tests;

public sealed class CustomerServiceTests
{
    [Fact]
    public async Task CreateAsync_ValidRequest_CreatesCustomer()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var service = new CustomerService(dbContext);

        var result = await service.CreateAsync(
            new CreateCustomerRequest(
                "  Customer One  ",
                "  customer@example.com  ",
                "  0901000001  ",
                "  Ho Chi Minh City  "));

        Assert.Equal("Customer One", result.Name);
        Assert.Equal("customer@example.com", result.Email);
        Assert.Equal("0901000001", result.Phone);
        Assert.Equal("Ho Chi Minh City", result.Address);
        Assert.True(result.IsActive);
        Assert.Equal(1, await dbContext.Customers.CountAsync());
    }

    [Fact]
    public async Task CreateAsync_DuplicateCustomerPhone_ThrowsConflictException()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var service = new CustomerService(dbContext);
        const string phone = "0901000002";

        await service.CreateAsync(new CreateCustomerRequest("Customer One", null, phone, null));

        var exception = await Assert.ThrowsAsync<ConflictException>(() =>
            service.CreateAsync(new CreateCustomerRequest("Customer Two", null, phone, null)));

        Assert.Equal("Customer phone already exists.", exception.Message);
    }

    [Fact]
    public async Task UpdateAsync_DuplicateCustomerPhone_ThrowsConflictException()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var service = new CustomerService(dbContext);
        var first = await service.CreateAsync(
            new CreateCustomerRequest("Customer One", null, "0901000003", null));
        var second = await service.CreateAsync(
            new CreateCustomerRequest("Customer Two", null, "0901000004", null));

        var exception = await Assert.ThrowsAsync<ConflictException>(() =>
            service.UpdateAsync(
                second.Id,
                new UpdateCustomerRequest("Customer Two", null, first.Phone, null)));

        Assert.Equal("Customer phone already exists.", exception.Message);
    }

    [Fact]
    public async Task GetByIdAsync_MissingCustomer_ThrowsNotFoundException()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var service = new CustomerService(dbContext);

        await Assert.ThrowsAsync<NotFoundException>(() => service.GetByIdAsync(Guid.NewGuid()));
    }

    [Fact]
    public async Task DeleteAsync_CustomerReferencedBySalesOrder_ThrowsConflictAndKeepsCustomer()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var service = new CustomerService(dbContext);
        var customer = await service.CreateAsync(
            new CreateCustomerRequest("Customer One", null, "0901000005", null));
        var now = DateTimeOffset.UtcNow;

        dbContext.SalesOrders.Add(new SalesOrder
        {
            Id = Guid.NewGuid(),
            OrderNumber = "SO-TEST-001",
            CustomerId = customer.Id,
            Status = SalesOrderStatus.Draft,
            PaymentStatus = PaymentStatus.Unpaid,
            TotalAmount = 0,
            OrderedAtUtc = now,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        });
        await dbContext.SaveChangesAsync();

        await Assert.ThrowsAsync<ConflictException>(() => service.DeleteAsync(customer.Id));

        Assert.True(await dbContext.Customers.AnyAsync(item => item.Id == customer.Id));
    }
}
