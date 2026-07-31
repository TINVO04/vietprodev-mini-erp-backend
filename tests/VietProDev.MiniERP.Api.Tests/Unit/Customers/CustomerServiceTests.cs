using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using VietProDev.MiniERP.Api.Common.Exceptions;
using VietProDev.MiniERP.Api.Data;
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
        var service = CreateService(dbContext);

        var result = await service.CreateAsync(
            new CreateCustomerRequest(
                "  Customer One  ",
                "  Customer@Example.COM  ",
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
    public async Task UpdateAsync_MixedCaseEmail_NormalizesEmailToLowercase()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var service = CreateService(dbContext);
        var customer = await service.CreateAsync(
            new CreateCustomerRequest("Customer One", null, "0901000009", null));

        var result = await service.UpdateAsync(
            customer.Id,
            new UpdateCustomerRequest(
                "Customer One",
                "  Updated.Customer@Example.COM  ",
                customer.Phone,
                null));

        Assert.Equal("updated.customer@example.com", result.Email);
        Assert.Equal(
            "updated.customer@example.com",
            (await dbContext.Customers.SingleAsync(item => item.Id == customer.Id)).Email);
    }

    [Fact]
    public async Task CreateAsync_DuplicateCustomerPhone_ThrowsConflictException()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var service = CreateService(dbContext);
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
        var service = CreateService(dbContext);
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
        var service = CreateService(dbContext);

        await Assert.ThrowsAsync<NotFoundException>(() => service.GetByIdAsync(Guid.NewGuid()));
    }

    [Fact]
    public async Task DeleteAsync_CustomerReferencedBySalesOrder_ThrowsConflictAndKeepsCustomer()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var service = CreateService(dbContext);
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

    [Fact]
    public async Task DeleteAsync_UnreferencedCustomer_DeactivatesAndHidesCustomer()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var service = CreateService(dbContext);
        var customer = await service.CreateAsync(
            new CreateCustomerRequest("Customer One", null, "0901000006", null));

        await service.DeleteAsync(customer.Id);

        var persistedCustomer = await dbContext.Customers
            .SingleAsync(item => item.Id == customer.Id);
        Assert.False(persistedCustomer.IsActive);
        Assert.Equal(customer.Phone, persistedCustomer.Phone);
        await Assert.ThrowsAsync<NotFoundException>(() => service.GetByIdAsync(customer.Id));
        var page = await service.GetAllAsync(new CustomerListQuery());
        Assert.DoesNotContain(page.Items, item => item.Id == customer.Id);
    }

    [Fact]
    public async Task CreateAsync_PhoneOwnedByDeactivatedCustomer_ThrowsConflictException()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var service = CreateService(dbContext);
        const string phone = "0901000008";
        var customer = await service.CreateAsync(
            new CreateCustomerRequest("Customer One", null, phone, null));
        await service.DeleteAsync(customer.Id);

        var exception = await Assert.ThrowsAsync<ConflictException>(() =>
            service.CreateAsync(new CreateCustomerRequest("Customer Two", null, phone, null)));

        Assert.Equal("Customer phone already exists.", exception.Message);
    }

    [Fact]
    public async Task GetAllAsync_SearchMatchesNameEmailOrPhoneAndExcludesInactiveCustomers()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var service = CreateService(dbContext);
        var nameMatch = await service.CreateAsync(
            new CreateCustomerRequest("Alpha Retail", null, "0903000001", null));
        var emailMatch = await service.CreateAsync(
            new CreateCustomerRequest(
                "Beta Retail",
                "sales@special-example.com",
                "0903000002",
                null));
        var phoneMatch = await service.CreateAsync(
            new CreateCustomerRequest("Gamma Retail", null, "0903999999", null));
        var inactiveMatch = await service.CreateAsync(
            new CreateCustomerRequest("Alpha Inactive", null, "0903000004", null));
        await service.DeleteAsync(inactiveMatch.Id);

        var nameResults = await service.GetAllAsync(new CustomerListQuery("  ALPHA  "));
        var emailResults = await service.GetAllAsync(new CustomerListQuery("SPECIAL-EXAMPLE"));
        var phoneResults = await service.GetAllAsync(new CustomerListQuery("999999"));

        Assert.Equal([nameMatch.Id], nameResults.Items.Select(item => item.Id));
        Assert.Equal([emailMatch.Id], emailResults.Items.Select(item => item.Id));
        Assert.Equal([phoneMatch.Id], phoneResults.Items.Select(item => item.Id));
    }

    [Fact]
    public async Task GetAllAsync_PaginatesUsingStableNameOrderingAndReturnsMetadata()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var service = CreateService(dbContext);
        await service.CreateAsync(
            new CreateCustomerRequest("Zulu Retail", null, "0904000001", null));
        await service.CreateAsync(
            new CreateCustomerRequest("Alpha Retail", null, "0904000002", null));
        await service.CreateAsync(
            new CreateCustomerRequest("Beta Retail", null, "0904000003", null));

        var secondPage = await service.GetAllAsync(new CustomerListQuery(Page: 2, Limit: 2));
        var beyondLastPage = await service.GetAllAsync(new CustomerListQuery(Page: 3, Limit: 2));

        Assert.Equal(["Zulu Retail"], secondPage.Items.Select(item => item.Name));
        Assert.Equal(3, secondPage.TotalItems);
        Assert.Equal(2, secondPage.TotalPages);
        Assert.True(secondPage.HasPreviousPage);
        Assert.False(secondPage.HasNextPage);
        Assert.Empty(beyondLastPage.Items);
        Assert.Equal(3, beyondLastPage.TotalItems);
    }

    [Fact]
    public async Task UpdateAsync_DeactivatedCustomer_ThrowsNotFoundException()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var service = CreateService(dbContext);
        var customer = await service.CreateAsync(
            new CreateCustomerRequest("Customer One", null, "0901000007", null));
        await service.DeleteAsync(customer.Id);

        await Assert.ThrowsAsync<NotFoundException>(() => service.UpdateAsync(
            customer.Id,
            new UpdateCustomerRequest("Updated Customer", null, customer.Phone, null)));
    }

    private static CustomerService CreateService(AppDbContext dbContext) =>
        new(dbContext, NullLogger<CustomerService>.Instance);
}
