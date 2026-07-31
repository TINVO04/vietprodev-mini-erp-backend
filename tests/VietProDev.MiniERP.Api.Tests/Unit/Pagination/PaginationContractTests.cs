using VietProDev.MiniERP.Api.Common.Pagination;
using VietProDev.MiniERP.Api.Data.Entities;
using VietProDev.MiniERP.Api.Features.Customers.Dtos;
using VietProDev.MiniERP.Api.Features.Customers.Validators;
using VietProDev.MiniERP.Api.Features.Products.Dtos;
using VietProDev.MiniERP.Api.Features.Products.Validators;
using VietProDev.MiniERP.Api.Features.PurchaseOrders.Dtos;
using VietProDev.MiniERP.Api.Features.PurchaseOrders.Validators;
using VietProDev.MiniERP.Api.Features.SalesOrders.Dtos;
using VietProDev.MiniERP.Api.Features.SalesOrders.Validators;

namespace VietProDev.MiniERP.Api.Tests;

public sealed class PaginationContractTests
{
    [Fact]
    public void PaginatedResponse_Create_ComputesMetadata()
    {
        var response = PaginatedResponse<int>.Create([21, 22], 3, 10, 22);

        Assert.Equal([21, 22], response.Items);
        Assert.Equal(3, response.Page);
        Assert.Equal(10, response.Limit);
        Assert.Equal(22, response.TotalItems);
        Assert.Equal(3, response.TotalPages);
        Assert.True(response.HasPreviousPage);
        Assert.False(response.HasNextPage);
    }

    [Fact]
    public void PaginatedResponse_Create_EmptyPageKeepsRequestedPage()
    {
        var response = PaginatedResponse<int>.Create([], 2, 20, 0);

        Assert.Empty(response.Items);
        Assert.Equal(2, response.Page);
        Assert.Equal(0, response.TotalPages);
        Assert.True(response.HasPreviousPage);
        Assert.False(response.HasNextPage);
    }

    [Fact]
    public void ListQueries_DefaultToFirstPageAndTwentyItems()
    {
        IPaginatedQuery[] queries =
        [
            new ProductListQuery(),
            new CustomerListQuery(),
            new SalesOrderListQuery(),
            new PurchaseOrderListQuery()
        ];

        Assert.All(queries, query =>
        {
            Assert.Equal(IPaginatedQuery.DefaultPage, query.Page);
            Assert.Equal(IPaginatedQuery.DefaultLimit, query.Limit);
        });
    }

    [Theory]
    [InlineData(0, 20, "Page")]
    [InlineData(1, 0, "Limit")]
    [InlineData(1, 101, "Limit")]
    public async Task ProductList_InvalidPagination_IsInvalid(
        int page,
        int limit,
        string propertyName)
    {
        var validator = new ProductListQueryValidator();
        var query = new ProductListQuery(Page: page, Limit: limit);

        var result = await validator.ValidateAsync(query);

        Assert.Contains(result.Errors, error => error.PropertyName == propertyName);
    }

    [Fact]
    public async Task CustomerList_MaximumLimit_IsValid()
    {
        var validator = new CustomerListQueryValidator();
        var query = new CustomerListQuery(Limit: IPaginatedQuery.MaximumLimit);

        var result = await validator.ValidateAsync(query);

        Assert.True(result.IsValid);
    }

    [Fact]
    public async Task SalesOrderList_InvalidStatus_IsInvalid()
    {
        var validator = new SalesOrderListQueryValidator();
        var query = new SalesOrderListQuery(Status: (SalesOrderStatus)999);

        var result = await validator.ValidateAsync(query);

        Assert.Contains(result.Errors, error => error.PropertyName == nameof(query.Status));
    }

    [Fact]
    public async Task PurchaseOrderList_ReversedDateRange_IsInvalid()
    {
        var validator = new PurchaseOrderListQueryValidator();
        var query = new PurchaseOrderListQuery(
            FromDate: new DateTimeOffset(2026, 7, 30, 0, 0, 0, TimeSpan.Zero),
            ToDate: new DateTimeOffset(2026, 7, 29, 23, 59, 59, TimeSpan.Zero));

        var result = await validator.ValidateAsync(query);

        Assert.Contains(result.Errors, error => error.PropertyName == nameof(query.ToDate));
    }

    [Fact]
    public async Task SalesOrderList_EqualDateBoundaries_AreValid()
    {
        var validator = new SalesOrderListQueryValidator();
        var boundary = new DateTimeOffset(2026, 7, 30, 0, 0, 0, TimeSpan.Zero);
        var query = new SalesOrderListQuery(
            Status: SalesOrderStatus.Confirmed,
            FromDate: boundary,
            ToDate: boundary);

        var result = await validator.ValidateAsync(query);

        Assert.True(result.IsValid);
    }
}
