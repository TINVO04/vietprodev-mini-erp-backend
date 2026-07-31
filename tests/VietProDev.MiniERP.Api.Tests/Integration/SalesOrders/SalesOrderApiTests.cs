using System.Net;
using System.Net.Http.Json;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using VietProDev.MiniERP.Api.Common.Authorization;
using VietProDev.MiniERP.Api.Common.Pagination;
using VietProDev.MiniERP.Api.Common.Responses;
using VietProDev.MiniERP.Api.Data;
using VietProDev.MiniERP.Api.Data.Entities;
using VietProDev.MiniERP.Api.Features.Categories.Dtos;
using VietProDev.MiniERP.Api.Features.Customers.Dtos;
using VietProDev.MiniERP.Api.Features.Products.Dtos;
using VietProDev.MiniERP.Api.Features.SalesOrders.Dtos;
using VietProDev.MiniERP.Api.Features.Units.Dtos;

namespace VietProDev.MiniERP.Api.Tests.Integration.SalesOrders;

public sealed class SalesOrderApiTests
{
    [Theory]
    [InlineData("GET", "/api/sales-orders")]
    [InlineData("GET", "/api/sales-orders/00000000-0000-0000-0000-000000000001")]
    [InlineData("POST", "/api/sales-orders")]
    [InlineData("POST", "/api/sales-orders/00000000-0000-0000-0000-000000000001/confirm")]
    [InlineData("POST", "/api/sales-orders/00000000-0000-0000-0000-000000000001/cancel")]
    public async Task SalesOrderEndpoint_WithoutToken_ReturnsUnifiedUnauthorized(
        string method,
        string url)
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(new HttpMethod(method), url);

        if (method == "POST")
        {
            request.Content = JsonContent.Create<object>(new { });
        }

        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("Bearer", response.Headers.WwwAuthenticate.Single().Scheme);
        var body = await response.Content.ReadFromJsonAsync<ApiResponse<object?>>();
        Assert.NotNull(body);
        Assert.False(body.Success);
        Assert.Null(body.Data);
        Assert.Equal(
            "Authentication is required or the access token is invalid.",
            body.Message);
    }

    [Theory]
    [InlineData(SystemRoles.Manager, "POST", "/api/sales-orders")]
    [InlineData(SystemRoles.Accountant, "POST", "/api/sales-orders")]
    [InlineData(SystemRoles.Staff, "POST", "/api/sales-orders/00000000-0000-0000-0000-000000000001/confirm")]
    [InlineData(SystemRoles.Accountant, "POST", "/api/sales-orders/00000000-0000-0000-0000-000000000001/cancel")]
    public async Task SalesOrderEndpoint_DisallowedRole_ReturnsUnifiedForbidden(
        string role,
        string method,
        string url)
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(role);
        using var request = new HttpRequestMessage(new HttpMethod(method), url)
        {
            Content = JsonContent.Create<object>(new { })
        };

        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ApiResponse<object?>>();
        Assert.NotNull(body);
        Assert.False(body.Success);
        Assert.Null(body.Data);
        Assert.Equal("You do not have permission to access this resource.", body.Message);
    }

    [Theory]
    [InlineData(SystemRoles.Admin)]
    [InlineData(SystemRoles.Manager)]
    [InlineData(SystemRoles.Staff)]
    [InlineData(SystemRoles.Accountant)]
    public async Task GetAll_AllowedRole_ReturnsOk(string role)
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(role);

        var response = await client.GetAsync("/api/sales-orders");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData(SystemRoles.Admin)]
    [InlineData(SystemRoles.Staff)]
    public async Task Create_AllowedRole_ReachesRequestValidation(string role)
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(role);

        var response = await client.PostAsJsonAsync("/api/sales-orders", new { });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Theory]
    [InlineData(SystemRoles.Admin)]
    [InlineData(SystemRoles.Manager)]
    public async Task Confirm_AllowedRole_ReachesBusinessEndpoint(string role)
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(role);

        var response = await client.PostAsync(
            $"/api/sales-orders/{Guid.NewGuid()}/confirm",
            null);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Create_ValidRequest_ReturnsCreatedDraftOrderWithBackendPriceAndTotals()
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(SystemRoles.Admin);
        var customer = await CreateCustomerAsync(client);
        var product = await CreateProductAsync(client, sellingPrice: 12.50m);
        await SeedInventoryAsync(factory, product.Id, 10);
        var request = new CreateSalesOrderRequest(
            customer.Id,
            [new CreateSalesOrderItemRequest(product.Id, 2)]);

        var response = await client.PostAsJsonAsync("/api/sales-orders", request);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ApiResponse<SalesOrderResponse>>();
        var salesOrder = Assert.IsType<SalesOrderResponse>(body?.Data);
        Assert.True(body!.Success);
        Assert.Null(body.Errors);
        Assert.Equal(SalesOrderStatus.Draft, salesOrder.Status);
        Assert.Equal(PaymentStatus.Unpaid, salesOrder.PaymentStatus);
        Assert.Equal(25m, salesOrder.TotalAmount);
        Assert.Null(salesOrder.ConfirmedAtUtc);
        Assert.Null(salesOrder.CancelledAtUtc);
        Assert.Equal($"/api/sales-orders/{salesOrder.Id}", response.Headers.Location?.AbsolutePath);

        var item = Assert.Single(salesOrder.Items);
        Assert.Equal(product.Id, item.ProductId);
        Assert.Equal(product.Name, item.ProductName);
        Assert.Equal(product.Sku, item.ProductSku);
        Assert.Equal(12.50m, item.UnitPrice);
        Assert.Equal(25m, item.LineTotal);
        await AssertInventoryQuantityAsync(factory, product.Id, 10);
        await AssertStockTransactionCountAsync(factory, 0);
    }

    [Fact]
    public async Task Create_ProductPriceChangesAfterCreation_DetailKeepsSnapshotPrice()
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(SystemRoles.Admin);
        var customer = await CreateCustomerAsync(client);
        var product = await CreateProductAsync(client, sellingPrice: 12.50m);
        await SeedInventoryAsync(factory, product.Id, 10);
        var createdOrder = await CreateSalesOrderAsync(client, customer.Id, product.Id, 2);
        await SetProductSellingPriceAsync(factory, product.Id, 99m);

        var response = await client.GetAsync($"/api/sales-orders/{createdOrder.Id}");

        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<ApiResponse<SalesOrderResponse>>();
        var detailedOrder = Assert.IsType<SalesOrderResponse>(body?.Data);
        var item = Assert.Single(detailedOrder.Items);
        Assert.Equal(12.50m, item.UnitPrice);
        Assert.Equal(25m, item.LineTotal);
        Assert.Equal(25m, detailedOrder.TotalAmount);
    }

    [Fact]
    public async Task GetAll_StatusFilterAndPagination_ReturnMatchingMetadata()
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(SystemRoles.Admin);
        var customer = await CreateCustomerAsync(client);
        var product = await CreateProductAsync(client);
        await SeedInventoryAsync(factory, product.Id, 10);
        var confirmedOrder = await CreateSalesOrderAsync(client, customer.Id, product.Id, 1);
        await CreateSalesOrderAsync(client, customer.Id, product.Id, 1);
        var confirmResponse = await client.PostAsync(
            $"/api/sales-orders/{confirmedOrder.Id}/confirm",
            null);
        confirmResponse.EnsureSuccessStatusCode();

        var response = await client.GetAsync(
            "/api/sales-orders?status=Confirmed&page=1&limit=1");
        response.EnsureSuccessStatusCode();

        var body = await response.Content
            .ReadFromJsonAsync<ApiResponse<PaginatedResponse<SalesOrderResponse>>>();
        var page = Assert.IsType<PaginatedResponse<SalesOrderResponse>>(body?.Data);
        var listedOrder = Assert.Single(page.Items);
        Assert.Equal(confirmedOrder.Id, listedOrder.Id);
        Assert.Equal(SalesOrderStatus.Confirmed, listedOrder.Status);
        Assert.Equal(1, page.TotalItems);
        Assert.Equal(1, page.TotalPages);
        Assert.Equal(1, page.Page);
        Assert.Equal(1, page.Limit);
    }

    [Theory]
    [InlineData("status=Invalid")]
    [InlineData("fromDate=2026-07-31T00%3A00%3A00Z&toDate=2026-07-30T00%3A00%3A00Z")]
    [InlineData("page=0")]
    public async Task GetAll_InvalidQuery_ReturnsUnifiedBadRequest(string query)
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(SystemRoles.Admin);

        var response = await client.GetAsync($"/api/sales-orders?{query}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ApiResponse<object?>>();
        Assert.NotNull(body);
        Assert.False(body.Success);
        Assert.Null(body.Data);
        Assert.NotNull(body.Errors);
    }

    [Fact]
    public async Task GetAll_NoOrders_ReturnsUnifiedEmptyList()
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(SystemRoles.Admin);

        var response = await client.GetAsync("/api/sales-orders");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content
            .ReadFromJsonAsync<ApiResponse<PaginatedResponse<SalesOrderResponse>>>();
        Assert.NotNull(body);
        Assert.True(body.Success);
        Assert.Null(body.Errors);
        var page = Assert.IsType<PaginatedResponse<SalesOrderResponse>>(body.Data);
        Assert.Empty(page.Items);
        Assert.Equal(0, page.TotalItems);
    }

    [Fact]
    public async Task GetById_MultipleItems_ReturnsItemsInStableProductOrder()
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(SystemRoles.Admin);
        var customer = await CreateCustomerAsync(client);
        var laterProduct = await CreateProductAsync(
            client,
            productName: $"Zulu Product {Guid.NewGuid():N}");
        var earlierProduct = await CreateProductAsync(
            client,
            productName: $"Alpha Product {Guid.NewGuid():N}");
        await SeedInventoryAsync(factory, laterProduct.Id, 10);
        await SeedInventoryAsync(factory, earlierProduct.Id, 10);
        var createResponse = await client.PostAsJsonAsync(
            "/api/sales-orders",
            new CreateSalesOrderRequest(
                customer.Id,
                [
                    new CreateSalesOrderItemRequest(laterProduct.Id, 1),
                    new CreateSalesOrderItemRequest(earlierProduct.Id, 2)
                ]));
        createResponse.EnsureSuccessStatusCode();
        var createBody = await createResponse.Content
            .ReadFromJsonAsync<ApiResponse<SalesOrderResponse>>();
        var createdOrder = Assert.IsType<SalesOrderResponse>(createBody?.Data);

        var response = await client.GetAsync($"/api/sales-orders/{createdOrder.Id}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ApiResponse<SalesOrderResponse>>();
        var order = Assert.IsType<SalesOrderResponse>(body?.Data);
        Assert.Equal(
            [earlierProduct.Id, laterProduct.Id],
            order.Items.Select(item => item.ProductId).ToArray());
        Assert.Equal(
            [earlierProduct.Name, laterProduct.Name],
            order.Items.Select(item => item.ProductName).ToArray());
    }

    [Fact]
    public async Task GetAll_RepeatedRequests_ReturnSameStableOrder()
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(SystemRoles.Admin);
        var customer = await CreateCustomerAsync(client);
        var product = await CreateProductAsync(client);
        await SeedInventoryAsync(factory, product.Id, 10);
        var firstCreatedOrder = await CreateSalesOrderAsync(client, customer.Id, product.Id, 1);
        var secondCreatedOrder = await CreateSalesOrderAsync(client, customer.Id, product.Id, 1);
        var expectedIds = new[] { firstCreatedOrder, secondCreatedOrder }
            .OrderByDescending(order => order.OrderedAtUtc)
            .ThenByDescending(order => order.Id)
            .Select(order => order.Id)
            .ToArray();

        var firstResponse = await client.GetAsync("/api/sales-orders");
        var secondResponse = await client.GetAsync("/api/sales-orders");

        firstResponse.EnsureSuccessStatusCode();
        secondResponse.EnsureSuccessStatusCode();
        var firstBody = await firstResponse.Content
            .ReadFromJsonAsync<ApiResponse<PaginatedResponse<SalesOrderResponse>>>();
        var secondBody = await secondResponse.Content
            .ReadFromJsonAsync<ApiResponse<PaginatedResponse<SalesOrderResponse>>>();
        var firstIds = Assert.IsType<PaginatedResponse<SalesOrderResponse>>(firstBody?.Data)
            .Items.Select(order => order.Id)
            .ToArray();
        var secondIds = Assert.IsType<PaginatedResponse<SalesOrderResponse>>(secondBody?.Data)
            .Items.Select(order => order.Id)
            .ToArray();
        Assert.Equal(expectedIds, firstIds);
        Assert.Equal(firstIds, secondIds);
    }

    [Fact]
    public async Task GetAllAndGetById_ExistingOrder_ReturnUnifiedSalesOrderResponses()
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(SystemRoles.Admin);
        var customer = await CreateCustomerAsync(client);
        var product = await CreateProductAsync(client);
        await SeedInventoryAsync(factory, product.Id, 10);
        var createdOrder = await CreateSalesOrderAsync(client, customer.Id, product.Id, 2);

        var listResponse = await client.GetAsync("/api/sales-orders");
        var detailResponse = await client.GetAsync($"/api/sales-orders/{createdOrder.Id}");

        Assert.Equal(HttpStatusCode.OK, listResponse.StatusCode);
        var listBody = await listResponse.Content
            .ReadFromJsonAsync<ApiResponse<PaginatedResponse<SalesOrderResponse>>>();
        Assert.True(listBody!.Success);
        var listedOrder = Assert.Single(
            Assert.IsType<PaginatedResponse<SalesOrderResponse>>(listBody.Data).Items);
        Assert.Equal(createdOrder.Id, listedOrder.Id);

        Assert.Equal(HttpStatusCode.OK, detailResponse.StatusCode);
        var detailBody = await detailResponse.Content
            .ReadFromJsonAsync<ApiResponse<SalesOrderResponse>>();
        Assert.True(detailBody!.Success);
        var detailedOrder = Assert.IsType<SalesOrderResponse>(detailBody.Data);
        Assert.Equal(createdOrder.Id, detailedOrder.Id);
        Assert.Equal(customer.Name, detailedOrder.CustomerName);
        Assert.Equal(product.Name, Assert.Single(detailedOrder.Items).ProductName);
    }

    [Fact]
    public async Task GetById_MissingOrder_ReturnsUnifiedNotFound()
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(SystemRoles.Admin);

        var response = await client.GetAsync($"/api/sales-orders/{Guid.NewGuid()}");

        await AssertUnifiedNotFoundAsync(response);
    }

    [Fact]
    public async Task Create_MissingCustomer_ReturnsUnifiedNotFoundWithoutPersistingOrder()
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(SystemRoles.Admin);
        var product = await CreateProductAsync(client);
        await SeedInventoryAsync(factory, product.Id, 10);
        var request = new CreateSalesOrderRequest(
            Guid.NewGuid(),
            [new CreateSalesOrderItemRequest(product.Id, 2)]);

        var response = await client.PostAsJsonAsync("/api/sales-orders", request);

        await AssertUnifiedNotFoundAsync(response);
        await AssertNoSalesOrdersOrStockTransactionsAsync(factory);
    }

    [Fact]
    public async Task Create_InactiveCustomer_ReturnsUnifiedNotFoundWithoutPersistingOrder()
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(SystemRoles.Admin);
        var customer = await CreateCustomerAsync(client);
        var product = await CreateProductAsync(client);
        await SeedInventoryAsync(factory, product.Id, 10);
        var deactivationResponse = await client.DeleteAsync($"/api/customers/{customer.Id}");
        deactivationResponse.EnsureSuccessStatusCode();

        var response = await client.PostAsJsonAsync(
            "/api/sales-orders",
            new CreateSalesOrderRequest(
                customer.Id,
                [new CreateSalesOrderItemRequest(product.Id, 2)]));

        await AssertUnifiedNotFoundAsync(response);
        await AssertNoSalesOrdersOrStockTransactionsAsync(factory);
    }

    [Fact]
    public async Task Create_MissingProduct_ReturnsUnifiedNotFoundWithoutPersistingOrder()
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(SystemRoles.Admin);
        var customer = await CreateCustomerAsync(client);

        var response = await client.PostAsJsonAsync(
            "/api/sales-orders",
            new CreateSalesOrderRequest(
                customer.Id,
                [new CreateSalesOrderItemRequest(Guid.NewGuid(), 2)]));

        await AssertUnifiedNotFoundAsync(response);
        await AssertNoSalesOrdersOrStockTransactionsAsync(factory);
    }

    [Fact]
    public async Task Create_InactiveProduct_ReturnsUnifiedNotFoundWithoutPersistingOrder()
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(SystemRoles.Admin);
        var customer = await CreateCustomerAsync(client);
        var product = await CreateProductAsync(client);
        await SeedInventoryAsync(factory, product.Id, 10);
        var deactivationResponse = await client.DeleteAsync($"/api/products/{product.Id}");
        deactivationResponse.EnsureSuccessStatusCode();

        var response = await client.PostAsJsonAsync(
            "/api/sales-orders",
            new CreateSalesOrderRequest(
                customer.Id,
                [new CreateSalesOrderItemRequest(product.Id, 2)]));

        await AssertUnifiedNotFoundAsync(response);
        await AssertNoSalesOrdersOrStockTransactionsAsync(factory);
    }

    [Fact]
    public async Task Create_MissingInventory_ReturnsUnifiedConflictWithoutPersistingOrder()
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(SystemRoles.Admin);
        var customer = await CreateCustomerAsync(client);
        var product = await CreateProductAsync(client);

        var response = await client.PostAsJsonAsync(
            "/api/sales-orders",
            new CreateSalesOrderRequest(
                customer.Id,
                [new CreateSalesOrderItemRequest(product.Id, 2)]));

        await AssertUnifiedConflictAsync(response);
        await AssertNoSalesOrdersOrStockTransactionsAsync(factory);
    }

    [Fact]
    public async Task Create_InsufficientInventory_ReturnsUnifiedConflictWithoutPersistingOrder()
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(SystemRoles.Admin);
        var customer = await CreateCustomerAsync(client);
        var product = await CreateProductAsync(client);
        await SeedInventoryAsync(factory, product.Id, 1.999m);

        var response = await client.PostAsJsonAsync(
            "/api/sales-orders",
            new CreateSalesOrderRequest(
                customer.Id,
                [new CreateSalesOrderItemRequest(product.Id, 2)]));

        await AssertUnifiedConflictAsync(response);
        await AssertNoSalesOrdersOrStockTransactionsAsync(factory);
        await AssertInventoryQuantityAsync(factory, product.Id, 1.999m);
    }

    [Fact]
    public async Task Create_NullItem_ReturnsUnifiedBadRequestWithoutPersistingOrder()
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(SystemRoles.Admin);
        var customer = await CreateCustomerAsync(client);
        var json = $$"""
            {
              "customerId": "{{customer.Id}}",
              "items": [null]
            }
            """;

        var response = await client.PostAsync(
            "/api/sales-orders",
            new StringContent(json, Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ApiResponse<object?>>();
        Assert.NotNull(body);
        Assert.False(body.Success);
        Assert.Null(body.Data);
        Assert.Contains(body.Errors!.Keys, key =>
            key.Contains("Items[0]", StringComparison.OrdinalIgnoreCase));
        await AssertNoSalesOrdersOrStockTransactionsAsync(factory);
    }

    [Fact]
    public async Task Create_MalformedJson_ReturnsUnifiedBadRequestWithoutPersistingOrder()
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(SystemRoles.Admin);
        const string malformedJson = """
            {
              "customerId": "not-finished",
              "items": [
            """;

        var response = await client.PostAsync(
            "/api/sales-orders",
            new StringContent(malformedJson, Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ApiResponse<object?>>();
        Assert.NotNull(body);
        Assert.False(body.Success);
        Assert.Null(body.Data);
        Assert.NotEmpty(body.Errors!);
        await AssertNoSalesOrdersOrStockTransactionsAsync(factory);
    }

    [Fact]
    public async Task Create_DuplicateProduct_ReturnsUnifiedBadRequestWithoutPersistingOrder()
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(SystemRoles.Admin);
        var customer = await CreateCustomerAsync(client);
        var product = await CreateProductAsync(client);
        await SeedInventoryAsync(factory, product.Id, 10);
        var request = new CreateSalesOrderRequest(
            customer.Id,
            [
                new CreateSalesOrderItemRequest(product.Id, 1),
                new CreateSalesOrderItemRequest(product.Id, 2)
            ]);

        var response = await client.PostAsJsonAsync("/api/sales-orders", request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ApiResponse<object?>>();
        Assert.NotNull(body);
        Assert.False(body.Success);
        Assert.Null(body.Data);
        Assert.Contains(nameof(CreateSalesOrderRequest.Items), body.Errors!.Keys);
        await AssertNoSalesOrdersOrStockTransactionsAsync(factory);
        await AssertInventoryQuantityAsync(factory, product.Id, 10);
    }

    [Fact]
    public async Task Create_InvalidNumericJsonValue_ReturnsUnifiedBadRequestWithoutPersistingOrder()
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(SystemRoles.Admin);
        var customer = await CreateCustomerAsync(client);
        var product = await CreateProductAsync(client);
        var json = $$"""
            {
              "customerId": "{{customer.Id}}",
              "items": [
                {
                  "productId": "{{product.Id}}",
                  "quantity": "two"
                }
              ]
            }
            """;

        var response = await client.PostAsync(
            "/api/sales-orders",
            new StringContent(json, Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ApiResponse<object?>>();
        Assert.NotNull(body);
        Assert.False(body.Success);
        Assert.Null(body.Data);
        Assert.Contains(body.Errors!.Keys, key =>
            key.Contains("quantity", StringComparison.OrdinalIgnoreCase));
        await AssertNoSalesOrdersOrStockTransactionsAsync(factory);
    }

    [Fact]
    public async Task Create_MissingItems_ReturnsUnifiedBadRequestWithoutPersistingOrder()
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(SystemRoles.Admin);
        var customer = await CreateCustomerAsync(client);

        var response = await client.PostAsJsonAsync(
            "/api/sales-orders",
            new CreateSalesOrderRequest(customer.Id, null));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ApiResponse<object?>>();
        Assert.NotNull(body);
        Assert.False(body.Success);
        Assert.Null(body.Data);
        Assert.Contains(nameof(CreateSalesOrderRequest.Items), body.Errors!.Keys);
        await AssertNoSalesOrdersOrStockTransactionsAsync(factory);
    }

    [Fact]
    public async Task Confirm_DraftOrder_ReturnsConfirmedOrderAndExportsInventoryOnce()
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(SystemRoles.Admin);
        var customer = await CreateCustomerAsync(client);
        var product = await CreateProductAsync(client);
        await SeedInventoryAsync(factory, product.Id, 10);
        var createdOrder = await CreateSalesOrderAsync(client, customer.Id, product.Id, 2);

        var response = await client.PostAsync(
            $"/api/sales-orders/{createdOrder.Id}/confirm",
            content: null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ApiResponse<SalesOrderResponse>>();
        Assert.NotNull(body);
        Assert.True(body.Success);
        Assert.Null(body.Errors);
        var confirmedOrder = Assert.IsType<SalesOrderResponse>(body.Data);
        Assert.Equal(SalesOrderStatus.Confirmed, confirmedOrder.Status);
        Assert.Equal(PaymentStatus.Unpaid, confirmedOrder.PaymentStatus);
        Assert.NotNull(confirmedOrder.ConfirmedAtUtc);
        Assert.Null(confirmedOrder.CancelledAtUtc);
        Assert.Equal(createdOrder.TotalAmount, confirmedOrder.TotalAmount);
        await AssertInventoryQuantityAsync(factory, product.Id, 8);
        await AssertSingleExportTransactionAsync(
            factory,
            product.Id,
            2,
            createdOrder.Id);

        var detailResponse = await client.GetAsync($"/api/sales-orders/{createdOrder.Id}");
        detailResponse.EnsureSuccessStatusCode();
        var detailBody = await detailResponse.Content
            .ReadFromJsonAsync<ApiResponse<SalesOrderResponse>>();
        var persistedOrder = Assert.IsType<SalesOrderResponse>(detailBody?.Data);
        Assert.Equal(SalesOrderStatus.Confirmed, persistedOrder.Status);
        Assert.Equal(confirmedOrder.ConfirmedAtUtc, persistedOrder.ConfirmedAtUtc);
    }

    [Fact]
    public async Task Confirm_MissingOrder_ReturnsUnifiedNotFound()
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(SystemRoles.Admin);

        var response = await client.PostAsync(
            $"/api/sales-orders/{Guid.NewGuid()}/confirm",
            content: null);

        await AssertUnifiedNotFoundAsync(response);
    }

    [Fact]
    public async Task Confirm_AlreadyConfirmedOrder_ReturnsUnifiedConflictWithoutDoubleExport()
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(SystemRoles.Admin);
        var customer = await CreateCustomerAsync(client);
        var product = await CreateProductAsync(client);
        await SeedInventoryAsync(factory, product.Id, 10);
        var createdOrder = await CreateSalesOrderAsync(client, customer.Id, product.Id, 2);
        var firstResponse = await client.PostAsync(
            $"/api/sales-orders/{createdOrder.Id}/confirm",
            content: null);
        firstResponse.EnsureSuccessStatusCode();
        var firstBody = await firstResponse.Content
            .ReadFromJsonAsync<ApiResponse<SalesOrderResponse>>();
        var firstConfirmation = Assert.IsType<SalesOrderResponse>(firstBody?.Data);

        var secondResponse = await client.PostAsync(
            $"/api/sales-orders/{createdOrder.Id}/confirm",
            content: null);

        await AssertUnifiedConflictAsync(secondResponse);
        await AssertInventoryQuantityAsync(factory, product.Id, 8);
        await AssertSingleExportTransactionAsync(
            factory,
            product.Id,
            2,
            createdOrder.Id);

        var detailResponse = await client.GetAsync($"/api/sales-orders/{createdOrder.Id}");
        detailResponse.EnsureSuccessStatusCode();
        var detailBody = await detailResponse.Content
            .ReadFromJsonAsync<ApiResponse<SalesOrderResponse>>();
        var persistedOrder = Assert.IsType<SalesOrderResponse>(detailBody?.Data);
        Assert.Equal(SalesOrderStatus.Confirmed, persistedOrder.Status);
        Assert.Equal(firstConfirmation.ConfirmedAtUtc, persistedOrder.ConfirmedAtUtc);
        Assert.Null(persistedOrder.CancelledAtUtc);
    }

    [Fact]
    public async Task Confirm_CancelledOrder_ReturnsUnifiedConflictWithoutExportingInventory()
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(SystemRoles.Admin);
        var customer = await CreateCustomerAsync(client);
        var product = await CreateProductAsync(client);
        await SeedInventoryAsync(factory, product.Id, 10);
        var createdOrder = await CreateSalesOrderAsync(client, customer.Id, product.Id, 2);
        var cancelResponse = await client.PostAsync(
            $"/api/sales-orders/{createdOrder.Id}/cancel",
            content: null);
        cancelResponse.EnsureSuccessStatusCode();
        var cancelBody = await cancelResponse.Content
            .ReadFromJsonAsync<ApiResponse<SalesOrderResponse>>();
        var cancelledOrder = Assert.IsType<SalesOrderResponse>(cancelBody?.Data);

        var response = await client.PostAsync(
            $"/api/sales-orders/{createdOrder.Id}/confirm",
            content: null);

        await AssertUnifiedConflictAsync(response);
        await AssertInventoryQuantityAsync(factory, product.Id, 10);
        await AssertStockTransactionCountAsync(factory, 0);

        var detailResponse = await client.GetAsync($"/api/sales-orders/{createdOrder.Id}");
        detailResponse.EnsureSuccessStatusCode();
        var detailBody = await detailResponse.Content
            .ReadFromJsonAsync<ApiResponse<SalesOrderResponse>>();
        var persistedOrder = Assert.IsType<SalesOrderResponse>(detailBody?.Data);
        Assert.Equal(SalesOrderStatus.Cancelled, persistedOrder.Status);
        Assert.Null(persistedOrder.ConfirmedAtUtc);
        Assert.Equal(cancelledOrder.CancelledAtUtc, persistedOrder.CancelledAtUtc);
    }

    [Fact]
    public async Task Confirm_InventoryBecomesInsufficient_ReturnsUnifiedConflictAndKeepsDraftOrder()
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(SystemRoles.Admin);
        var customer = await CreateCustomerAsync(client);
        var product = await CreateProductAsync(client);
        await SeedInventoryAsync(factory, product.Id, 10);
        var createdOrder = await CreateSalesOrderAsync(client, customer.Id, product.Id, 2);
        await SetInventoryQuantityAsync(factory, product.Id, 1.999m);

        var response = await client.PostAsync(
            $"/api/sales-orders/{createdOrder.Id}/confirm",
            content: null);

        await AssertUnifiedConflictAsync(response);
        await AssertInventoryQuantityAsync(factory, product.Id, 1.999m);
        await AssertStockTransactionCountAsync(factory, 0);

        var detailResponse = await client.GetAsync($"/api/sales-orders/{createdOrder.Id}");
        detailResponse.EnsureSuccessStatusCode();
        var detailBody = await detailResponse.Content
            .ReadFromJsonAsync<ApiResponse<SalesOrderResponse>>();
        var persistedOrder = Assert.IsType<SalesOrderResponse>(detailBody?.Data);
        Assert.Equal(SalesOrderStatus.Draft, persistedOrder.Status);
        Assert.Null(persistedOrder.ConfirmedAtUtc);
        Assert.Null(persistedOrder.CancelledAtUtc);
    }

    [Fact]
    public async Task Cancel_DraftOrder_ReturnsCancelledOrderWithoutChangingInventory()
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(SystemRoles.Admin);
        var customer = await CreateCustomerAsync(client);
        var product = await CreateProductAsync(client);
        await SeedInventoryAsync(factory, product.Id, 10);
        var createdOrder = await CreateSalesOrderAsync(client, customer.Id, product.Id, 2);

        var response = await client.PostAsync(
            $"/api/sales-orders/{createdOrder.Id}/cancel",
            content: null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ApiResponse<SalesOrderResponse>>();
        Assert.NotNull(body);
        Assert.True(body.Success);
        Assert.Null(body.Errors);
        var cancelledOrder = Assert.IsType<SalesOrderResponse>(body.Data);
        Assert.Equal(SalesOrderStatus.Cancelled, cancelledOrder.Status);
        Assert.Equal(PaymentStatus.Unpaid, cancelledOrder.PaymentStatus);
        Assert.Null(cancelledOrder.ConfirmedAtUtc);
        Assert.NotNull(cancelledOrder.CancelledAtUtc);
        Assert.Equal(createdOrder.TotalAmount, cancelledOrder.TotalAmount);
        await AssertInventoryQuantityAsync(factory, product.Id, 10);
        await AssertStockTransactionCountAsync(factory, 0);

        var detailResponse = await client.GetAsync($"/api/sales-orders/{createdOrder.Id}");
        detailResponse.EnsureSuccessStatusCode();
        var detailBody = await detailResponse.Content
            .ReadFromJsonAsync<ApiResponse<SalesOrderResponse>>();
        var persistedOrder = Assert.IsType<SalesOrderResponse>(detailBody?.Data);
        Assert.Equal(SalesOrderStatus.Cancelled, persistedOrder.Status);
        Assert.Equal(cancelledOrder.CancelledAtUtc, persistedOrder.CancelledAtUtc);
    }

    [Fact]
    public async Task Cancel_MissingOrder_ReturnsUnifiedNotFound()
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(SystemRoles.Admin);

        var response = await client.PostAsync(
            $"/api/sales-orders/{Guid.NewGuid()}/cancel",
            content: null);

        await AssertUnifiedNotFoundAsync(response);
    }

    [Fact]
    public async Task Cancel_AlreadyCancelledOrder_ReturnsUnifiedConflictWithoutChangingInventory()
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(SystemRoles.Admin);
        var customer = await CreateCustomerAsync(client);
        var product = await CreateProductAsync(client);
        await SeedInventoryAsync(factory, product.Id, 10);
        var createdOrder = await CreateSalesOrderAsync(client, customer.Id, product.Id, 2);
        var firstResponse = await client.PostAsync(
            $"/api/sales-orders/{createdOrder.Id}/cancel",
            content: null);
        firstResponse.EnsureSuccessStatusCode();
        var firstBody = await firstResponse.Content
            .ReadFromJsonAsync<ApiResponse<SalesOrderResponse>>();
        var firstCancellation = Assert.IsType<SalesOrderResponse>(firstBody?.Data);

        var secondResponse = await client.PostAsync(
            $"/api/sales-orders/{createdOrder.Id}/cancel",
            content: null);

        await AssertUnifiedConflictAsync(secondResponse);
        await AssertInventoryQuantityAsync(factory, product.Id, 10);
        await AssertStockTransactionCountAsync(factory, 0);

        var detailResponse = await client.GetAsync($"/api/sales-orders/{createdOrder.Id}");
        detailResponse.EnsureSuccessStatusCode();
        var detailBody = await detailResponse.Content
            .ReadFromJsonAsync<ApiResponse<SalesOrderResponse>>();
        var persistedOrder = Assert.IsType<SalesOrderResponse>(detailBody?.Data);
        Assert.Equal(SalesOrderStatus.Cancelled, persistedOrder.Status);
        Assert.Null(persistedOrder.ConfirmedAtUtc);
        Assert.Equal(firstCancellation.CancelledAtUtc, persistedOrder.CancelledAtUtc);
    }

    [Fact]
    public async Task Cancel_ConfirmedOrder_ReturnsUnifiedConflictWithoutReversingInventory()
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(SystemRoles.Admin);
        var customer = await CreateCustomerAsync(client);
        var product = await CreateProductAsync(client);
        await SeedInventoryAsync(factory, product.Id, 10);
        var createdOrder = await CreateSalesOrderAsync(client, customer.Id, product.Id, 2);
        var confirmResponse = await client.PostAsync(
            $"/api/sales-orders/{createdOrder.Id}/confirm",
            content: null);
        confirmResponse.EnsureSuccessStatusCode();
        var confirmBody = await confirmResponse.Content
            .ReadFromJsonAsync<ApiResponse<SalesOrderResponse>>();
        var confirmedOrder = Assert.IsType<SalesOrderResponse>(confirmBody?.Data);

        var response = await client.PostAsync(
            $"/api/sales-orders/{createdOrder.Id}/cancel",
            content: null);

        await AssertUnifiedConflictAsync(response);
        await AssertInventoryQuantityAsync(factory, product.Id, 8);
        await AssertSingleExportTransactionAsync(
            factory,
            product.Id,
            2,
            createdOrder.Id);

        var detailResponse = await client.GetAsync($"/api/sales-orders/{createdOrder.Id}");
        detailResponse.EnsureSuccessStatusCode();
        var detailBody = await detailResponse.Content
            .ReadFromJsonAsync<ApiResponse<SalesOrderResponse>>();
        var persistedOrder = Assert.IsType<SalesOrderResponse>(detailBody?.Data);
        Assert.Equal(SalesOrderStatus.Confirmed, persistedOrder.Status);
        Assert.Equal(confirmedOrder.ConfirmedAtUtc, persistedOrder.ConfirmedAtUtc);
        Assert.Null(persistedOrder.CancelledAtUtc);
    }

    private static async Task AssertUnifiedNotFoundAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ApiResponse<object?>>();
        Assert.NotNull(body);
        Assert.False(body.Success);
        Assert.Null(body.Data);
        Assert.Null(body.Errors);
    }

    private static async Task AssertUnifiedConflictAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ApiResponse<object?>>();
        Assert.NotNull(body);
        Assert.False(body.Success);
        Assert.Null(body.Data);
        Assert.Null(body.Errors);
    }

    private static async Task AssertNoSalesOrdersOrStockTransactionsAsync(
        MiniErpApiFactory factory)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.Empty(await dbContext.SalesOrders.ToListAsync());
        Assert.Empty(await dbContext.StockTransactions.ToListAsync());
    }

    private static async Task AssertInventoryQuantityAsync(
        MiniErpApiFactory factory,
        Guid productId,
        decimal expectedQuantity)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var inventory = await dbContext.Inventory
            .AsNoTracking()
            .SingleAsync(item => item.ProductId == productId);
        Assert.Equal(expectedQuantity, inventory.Quantity);
    }

    private static async Task AssertStockTransactionCountAsync(
        MiniErpApiFactory factory,
        int expectedCount)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.Equal(expectedCount, await dbContext.StockTransactions.CountAsync());
    }

    private static async Task AssertSingleExportTransactionAsync(
        MiniErpApiFactory factory,
        Guid productId,
        decimal quantity,
        Guid salesOrderId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var transaction = Assert.Single(await dbContext.StockTransactions
            .AsNoTracking()
            .ToListAsync());
        Assert.Equal(productId, transaction.ProductId);
        Assert.Equal(StockTransactionType.Export, transaction.Type);
        Assert.Equal(quantity, transaction.Quantity);
        Assert.Equal("SALES_ORDER", transaction.ReferenceType);
        Assert.Equal(salesOrderId, transaction.ReferenceId);
    }

    private static async Task SeedInventoryAsync(
        MiniErpApiFactory factory,
        Guid productId,
        decimal quantity)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        dbContext.Inventory.Add(new Inventory
        {
            Id = Guid.NewGuid(),
            ProductId = productId,
            Quantity = quantity,
            UpdatedAtUtc = DateTimeOffset.UtcNow
        });
        await dbContext.SaveChangesAsync();
    }

    private static async Task SetInventoryQuantityAsync(
        MiniErpApiFactory factory,
        Guid productId,
        decimal quantity)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var inventory = await dbContext.Inventory
            .SingleAsync(item => item.ProductId == productId);
        inventory.Quantity = quantity;
        inventory.UpdatedAtUtc = DateTimeOffset.UtcNow;
        await dbContext.SaveChangesAsync();
    }

    private static async Task SetProductSellingPriceAsync(
        MiniErpApiFactory factory,
        Guid productId,
        decimal sellingPrice)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var product = await dbContext.Products.SingleAsync(item => item.Id == productId);
        product.SellingPrice = sellingPrice;
        product.UpdatedAtUtc = DateTimeOffset.UtcNow;
        await dbContext.SaveChangesAsync();
    }

    private static async Task<SalesOrderResponse> CreateSalesOrderAsync(
        HttpClient client,
        Guid customerId,
        Guid productId,
        decimal quantity)
    {
        var response = await client.PostAsJsonAsync(
            "/api/sales-orders",
            new CreateSalesOrderRequest(
                customerId,
                [new CreateSalesOrderItemRequest(productId, quantity)]));
        response.EnsureSuccessStatusCode();

        var body = await response.Content.ReadFromJsonAsync<ApiResponse<SalesOrderResponse>>();
        return Assert.IsType<SalesOrderResponse>(body?.Data);
    }

    private static async Task<CustomerResponse> CreateCustomerAsync(HttpClient client)
    {
        var response = await client.PostAsJsonAsync(
            "/api/customers",
            new CreateCustomerRequest(
                $"Customer {Guid.NewGuid():N}",
                null,
                null,
                null));
        response.EnsureSuccessStatusCode();

        var body = await response.Content.ReadFromJsonAsync<ApiResponse<CustomerResponse>>();
        return Assert.IsType<CustomerResponse>(body?.Data);
    }

    private static Task<ProductResponse> CreateProductAsync(
        HttpClient client,
        decimal sellingPrice = 15) =>
        CreateProductAsync(client, $"Product {Guid.NewGuid():N}", sellingPrice);

    private static async Task<ProductResponse> CreateProductAsync(
        HttpClient client,
        string productName,
        decimal sellingPrice = 15)
    {
        var category = await CreateCategoryAsync(client);
        var unit = await CreateUnitAsync(client);
        var response = await client.PostAsJsonAsync(
            "/api/products",
            new CreateProductRequest(
                productName,
                $"SKU-{Guid.NewGuid():N}",
                null,
                10,
                sellingPrice,
                category.Id,
                unit.Id));
        response.EnsureSuccessStatusCode();

        var body = await response.Content.ReadFromJsonAsync<ApiResponse<ProductResponse>>();
        return Assert.IsType<ProductResponse>(body?.Data);
    }

    private static async Task<CategoryResponse> CreateCategoryAsync(HttpClient client)
    {
        var response = await client.PostAsJsonAsync(
            "/api/categories",
            new CreateCategoryRequest($"Category {Guid.NewGuid():N}", null));
        response.EnsureSuccessStatusCode();

        var body = await response.Content.ReadFromJsonAsync<ApiResponse<CategoryResponse>>();
        return Assert.IsType<CategoryResponse>(body?.Data);
    }

    private static async Task<UnitResponse> CreateUnitAsync(HttpClient client)
    {
        var response = await client.PostAsJsonAsync(
            "/api/units",
            new CreateUnitRequest($"Unit {Guid.NewGuid():N}", null));
        response.EnsureSuccessStatusCode();

        var body = await response.Content.ReadFromJsonAsync<ApiResponse<UnitResponse>>();
        return Assert.IsType<UnitResponse>(body?.Data);
    }
}
