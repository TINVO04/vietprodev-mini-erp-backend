using System.Net;
using System.Net.Http.Json;
using System.Text;
using VietProDev.MiniERP.Api.Common.Authorization;
using VietProDev.MiniERP.Api.Common.Pagination;
using VietProDev.MiniERP.Api.Common.Responses;
using VietProDev.MiniERP.Api.Data.Entities;
using VietProDev.MiniERP.Api.Features.Categories.Dtos;
using VietProDev.MiniERP.Api.Features.Inventory.Dtos;
using VietProDev.MiniERP.Api.Features.Products.Dtos;
using VietProDev.MiniERP.Api.Features.PurchaseOrders.Dtos;
using VietProDev.MiniERP.Api.Features.Suppliers.Dtos;
using VietProDev.MiniERP.Api.Features.Units.Dtos;

namespace VietProDev.MiniERP.Api.Tests.Integration.PurchaseOrders;

public sealed class PurchaseOrderApiTests
{
    [Theory]
    [InlineData("GET", "/api/purchase-orders")]
    [InlineData("GET", "/api/purchase-orders/00000000-0000-0000-0000-000000000001")]
    [InlineData("POST", "/api/purchase-orders")]
    [InlineData("POST", "/api/purchase-orders/00000000-0000-0000-0000-000000000001/confirm")]
    [InlineData("POST", "/api/purchase-orders/00000000-0000-0000-0000-000000000001/cancel")]
    public async Task PurchaseOrderEndpoint_WithoutToken_ReturnsUnifiedUnauthorized(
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
    [InlineData(SystemRoles.Manager, "POST", "/api/purchase-orders")]
    [InlineData(SystemRoles.Accountant, "POST", "/api/purchase-orders")]
    [InlineData(SystemRoles.Staff, "POST", "/api/purchase-orders/00000000-0000-0000-0000-000000000001/confirm")]
    [InlineData(SystemRoles.Accountant, "POST", "/api/purchase-orders/00000000-0000-0000-0000-000000000001/cancel")]
    public async Task PurchaseOrderEndpoint_DisallowedRole_ReturnsUnifiedForbidden(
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

        var response = await client.GetAsync("/api/purchase-orders");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData(SystemRoles.Admin)]
    [InlineData(SystemRoles.Staff)]
    public async Task Create_AllowedRole_ReachesRequestValidation(string role)
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(role);

        var response = await client.PostAsJsonAsync("/api/purchase-orders", new { });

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
            $"/api/purchase-orders/{Guid.NewGuid()}/confirm",
            null);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task GetProducts_QueryBindsSearchCategoryFilterAndPaginationMetadata()
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(SystemRoles.Admin);
        var expected = await CreateProductAsync(client, "Alpha Search Product");
        await CreateProductAsync(client, "Beta Product");

        var response = await client.GetAsync(
            $"/api/products?search=alpha&categoryId={expected.CategoryId}&page=1&limit=1");
        response.EnsureSuccessStatusCode();

        var body = await response.Content
            .ReadFromJsonAsync<ApiResponse<PaginatedResponse<ProductResponse>>>();
        var page = Assert.IsType<PaginatedResponse<ProductResponse>>(body?.Data);
        Assert.Equal([expected.Id], page.Items.Select(item => item.Id));
        Assert.Equal(1, page.Page);
        Assert.Equal(1, page.Limit);
        Assert.Equal(1, page.TotalItems);
        Assert.Equal(1, page.TotalPages);
    }

    [Theory]
    [InlineData("page=0")]
    [InlineData("limit=101")]
    public async Task GetProducts_InvalidPagination_ReturnsUnifiedBadRequest(string query)
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(SystemRoles.Admin);

        var response = await client.GetAsync($"/api/products?{query}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ApiResponse<object?>>();
        Assert.NotNull(body);
        Assert.False(body.Success);
        Assert.Null(body.Data);
        Assert.NotNull(body.Errors);
    }

    [Fact]
    public async Task Create_ValidRequest_ReturnsCreatedDraftOrderWithBackendCalculatedTotals()
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(SystemRoles.Admin);
        var supplier = await CreateSupplierAsync(client);
        var product = await CreateProductAsync(client);
        var request = new CreatePurchaseOrderRequest(
            supplier.Id,
            [new CreatePurchaseOrderItemRequest(product.Id, 2, 12.50m)]);

        var response = await client.PostAsJsonAsync("/api/purchase-orders", request);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ApiResponse<PurchaseOrderResponse>>();
        var purchaseOrder = Assert.IsType<PurchaseOrderResponse>(body?.Data);
        Assert.True(body!.Success);
        Assert.Equal(PurchaseOrderStatus.Draft, purchaseOrder.Status);
        Assert.Equal(25m, purchaseOrder.TotalAmount);
        Assert.Null(purchaseOrder.ConfirmedAtUtc);
        Assert.Null(purchaseOrder.CancelledAtUtc);
        Assert.Equal($"/api/purchase-orders/{purchaseOrder.Id}", response.Headers.Location?.AbsolutePath);

        var item = Assert.Single(purchaseOrder.Items);
        Assert.Equal(product.Id, item.ProductId);
        Assert.Equal(product.Name, item.ProductName);
        Assert.Equal(25m, item.LineTotal);
    }

    [Fact]
    public async Task GetAll_StatusFilterAndPagination_ReturnMatchingMetadata()
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(SystemRoles.Admin);
        var supplier = await CreateSupplierAsync(client);
        var product = await CreateProductAsync(client);
        var confirmedOrder = await CreatePurchaseOrderAsync(client, supplier.Id, product.Id);
        await CreatePurchaseOrderAsync(client, supplier.Id, product.Id);
        var confirmResponse = await client.PostAsync(
            $"/api/purchase-orders/{confirmedOrder.Id}/confirm",
            null);
        confirmResponse.EnsureSuccessStatusCode();

        var response = await client.GetAsync(
            "/api/purchase-orders?status=Confirmed&page=1&limit=1");
        response.EnsureSuccessStatusCode();

        var body = await response.Content
            .ReadFromJsonAsync<ApiResponse<PaginatedResponse<PurchaseOrderResponse>>>();
        var page = Assert.IsType<PaginatedResponse<PurchaseOrderResponse>>(body?.Data);
        var listedOrder = Assert.Single(page.Items);
        Assert.Equal(confirmedOrder.Id, listedOrder.Id);
        Assert.Equal(PurchaseOrderStatus.Confirmed, listedOrder.Status);
        Assert.Equal(1, page.TotalItems);
        Assert.Equal(1, page.TotalPages);
        Assert.Equal(1, page.Page);
        Assert.Equal(1, page.Limit);
    }

    [Theory]
    [InlineData("status=Invalid")]
    [InlineData("fromDate=2026-07-31T00%3A00%3A00Z&toDate=2026-07-30T00%3A00%3A00Z")]
    [InlineData("limit=101")]
    public async Task GetAll_InvalidQuery_ReturnsUnifiedBadRequest(string query)
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(SystemRoles.Admin);

        var response = await client.GetAsync($"/api/purchase-orders?{query}");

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

        var response = await client.GetAsync("/api/purchase-orders");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content
            .ReadFromJsonAsync<ApiResponse<PaginatedResponse<PurchaseOrderResponse>>>();
        Assert.NotNull(body);
        Assert.True(body.Success);
        Assert.Null(body.Errors);
        var page = Assert.IsType<PaginatedResponse<PurchaseOrderResponse>>(body.Data);
        Assert.Empty(page.Items);
        Assert.Equal(0, page.TotalItems);
    }

    [Fact]
    public async Task GetById_MultipleItems_ReturnsItemsInStableProductOrder()
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(SystemRoles.Admin);
        var supplier = await CreateSupplierAsync(client);
        var laterProduct = await CreateProductAsync(client, $"Zulu Product {Guid.NewGuid():N}");
        var earlierProduct = await CreateProductAsync(client, $"Alpha Product {Guid.NewGuid():N}");
        var createResponse = await client.PostAsJsonAsync(
            "/api/purchase-orders",
            new CreatePurchaseOrderRequest(
                supplier.Id,
                [
                    new CreatePurchaseOrderItemRequest(laterProduct.Id, 1, 10),
                    new CreatePurchaseOrderItemRequest(earlierProduct.Id, 2, 12.50m)
                ]));
        createResponse.EnsureSuccessStatusCode();
        var createBody = await createResponse.Content
            .ReadFromJsonAsync<ApiResponse<PurchaseOrderResponse>>();
        var createdOrder = Assert.IsType<PurchaseOrderResponse>(createBody?.Data);

        var response = await client.GetAsync($"/api/purchase-orders/{createdOrder.Id}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ApiResponse<PurchaseOrderResponse>>();
        var order = Assert.IsType<PurchaseOrderResponse>(body?.Data);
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
        var supplier = await CreateSupplierAsync(client);
        var product = await CreateProductAsync(client);
        var firstCreatedOrder = await CreatePurchaseOrderAsync(client, supplier.Id, product.Id);
        var secondCreatedOrder = await CreatePurchaseOrderAsync(client, supplier.Id, product.Id);
        var expectedIds = new[] { firstCreatedOrder, secondCreatedOrder }
            .OrderByDescending(order => order.OrderedAtUtc)
            .ThenByDescending(order => order.Id)
            .Select(order => order.Id)
            .ToArray();

        var firstResponse = await client.GetAsync("/api/purchase-orders");
        var secondResponse = await client.GetAsync("/api/purchase-orders");

        firstResponse.EnsureSuccessStatusCode();
        secondResponse.EnsureSuccessStatusCode();
        var firstBody = await firstResponse.Content
            .ReadFromJsonAsync<ApiResponse<PaginatedResponse<PurchaseOrderResponse>>>();
        var secondBody = await secondResponse.Content
            .ReadFromJsonAsync<ApiResponse<PaginatedResponse<PurchaseOrderResponse>>>();
        var firstIds = Assert.IsType<PaginatedResponse<PurchaseOrderResponse>>(firstBody?.Data)
            .Items.Select(order => order.Id)
            .ToArray();
        var secondIds = Assert.IsType<PaginatedResponse<PurchaseOrderResponse>>(secondBody?.Data)
            .Items.Select(order => order.Id)
            .ToArray();
        Assert.Equal(expectedIds, firstIds);
        Assert.Equal(firstIds, secondIds);
    }

    [Fact]
    public async Task GetAllAndGetById_ExistingOrder_ReturnUnifiedPurchaseOrderResponses()
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(SystemRoles.Admin);
        var supplier = await CreateSupplierAsync(client);
        var product = await CreateProductAsync(client);
        var createdOrder = await CreatePurchaseOrderAsync(client, supplier.Id, product.Id);

        var listResponse = await client.GetAsync("/api/purchase-orders");
        var detailResponse = await client.GetAsync($"/api/purchase-orders/{createdOrder.Id}");

        Assert.Equal(HttpStatusCode.OK, listResponse.StatusCode);
        var listBody = await listResponse.Content
            .ReadFromJsonAsync<ApiResponse<PaginatedResponse<PurchaseOrderResponse>>>();
        Assert.True(listBody!.Success);
        var listedOrder = Assert.Single(
            Assert.IsType<PaginatedResponse<PurchaseOrderResponse>>(listBody.Data).Items);
        Assert.Equal(createdOrder.Id, listedOrder.Id);

        Assert.Equal(HttpStatusCode.OK, detailResponse.StatusCode);
        var detailBody = await detailResponse.Content
            .ReadFromJsonAsync<ApiResponse<PurchaseOrderResponse>>();
        Assert.True(detailBody!.Success);
        var detailedOrder = Assert.IsType<PurchaseOrderResponse>(detailBody.Data);
        Assert.Equal(createdOrder.Id, detailedOrder.Id);
        Assert.Equal(supplier.Name, detailedOrder.SupplierName);
        Assert.Equal(product.Name, Assert.Single(detailedOrder.Items).ProductName);
    }

    [Fact]
    public async Task Confirm_DraftOrder_ReturnsConfirmedOrderAndImportsInventoryOnce()
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(SystemRoles.Admin);
        var supplier = await CreateSupplierAsync(client);
        var product = await CreateProductAsync(client);
        var createdOrder = await CreatePurchaseOrderAsync(client, supplier.Id, product.Id);

        var response = await client.PostAsync(
            $"/api/purchase-orders/{createdOrder.Id}/confirm",
            content: null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ApiResponse<PurchaseOrderResponse>>();
        var confirmedOrder = Assert.IsType<PurchaseOrderResponse>(body?.Data);
        Assert.True(body!.Success);
        Assert.Equal(PurchaseOrderStatus.Confirmed, confirmedOrder.Status);
        Assert.NotNull(confirmedOrder.ConfirmedAtUtc);
        Assert.Null(confirmedOrder.CancelledAtUtc);

        var inventoryResponse = await client.GetAsync($"/api/inventory/products/{product.Id}");
        Assert.Equal(HttpStatusCode.OK, inventoryResponse.StatusCode);
        var inventoryBody = await inventoryResponse.Content
            .ReadFromJsonAsync<ApiResponse<InventoryResponse>>();
        Assert.Equal(2m, Assert.IsType<InventoryResponse>(inventoryBody?.Data).Quantity);

        var transactionsResponse = await client.GetAsync("/api/inventory/transactions");
        Assert.Equal(HttpStatusCode.OK, transactionsResponse.StatusCode);
        var transactionsBody = await transactionsResponse.Content
            .ReadFromJsonAsync<ApiResponse<IReadOnlyList<StockTransactionResponse>>>();
        var transaction = Assert.Single(
            Assert.IsAssignableFrom<IReadOnlyList<StockTransactionResponse>>(transactionsBody?.Data));
        Assert.Equal(StockTransactionType.Import, transaction.Type);
        Assert.Equal(2m, transaction.Quantity);
        Assert.Equal("PURCHASE_ORDER", transaction.ReferenceType);
        Assert.Equal(createdOrder.Id, transaction.ReferenceId);
    }

    [Fact]
    public async Task Confirm_AlreadyConfirmedOrder_ReturnsUnifiedConflictWithoutDoubleImport()
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(SystemRoles.Admin);
        var supplier = await CreateSupplierAsync(client);
        var product = await CreateProductAsync(client);
        var createdOrder = await CreatePurchaseOrderAsync(client, supplier.Id, product.Id);
        var firstResponse = await client.PostAsync(
            $"/api/purchase-orders/{createdOrder.Id}/confirm",
            content: null);
        firstResponse.EnsureSuccessStatusCode();

        var secondResponse = await client.PostAsync(
            $"/api/purchase-orders/{createdOrder.Id}/confirm",
            content: null);

        Assert.Equal(HttpStatusCode.Conflict, secondResponse.StatusCode);
        var body = await secondResponse.Content.ReadFromJsonAsync<ApiResponse<object?>>();
        Assert.NotNull(body);
        Assert.False(body.Success);
        Assert.Null(body.Data);

        var inventoryResponse = await client.GetAsync($"/api/inventory/products/{product.Id}");
        var inventoryBody = await inventoryResponse.Content
            .ReadFromJsonAsync<ApiResponse<InventoryResponse>>();
        Assert.Equal(2m, Assert.IsType<InventoryResponse>(inventoryBody?.Data).Quantity);

        var transactionsResponse = await client.GetAsync("/api/inventory/transactions");
        var transactionsBody = await transactionsResponse.Content
            .ReadFromJsonAsync<ApiResponse<IReadOnlyList<StockTransactionResponse>>>();
        Assert.Single(Assert.IsAssignableFrom<IReadOnlyList<StockTransactionResponse>>(
            transactionsBody?.Data));
    }

    [Fact]
    public async Task Confirm_CancelledOrder_ReturnsUnifiedConflictWithoutImportingInventory()
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(SystemRoles.Admin);
        var supplier = await CreateSupplierAsync(client);
        var product = await CreateProductAsync(client);
        var createdOrder = await CreatePurchaseOrderAsync(client, supplier.Id, product.Id);
        var cancelResponse = await client.PostAsync(
            $"/api/purchase-orders/{createdOrder.Id}/cancel",
            content: null);
        cancelResponse.EnsureSuccessStatusCode();

        var response = await client.PostAsync(
            $"/api/purchase-orders/{createdOrder.Id}/confirm",
            content: null);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ApiResponse<object?>>();
        Assert.NotNull(body);
        Assert.False(body.Success);
        Assert.Null(body.Data);

        var inventoryResponse = await client.GetAsync($"/api/inventory/products/{product.Id}");
        Assert.Equal(HttpStatusCode.OK, inventoryResponse.StatusCode);
        var inventoryBody = await inventoryResponse.Content
            .ReadFromJsonAsync<ApiResponse<InventoryResponse>>();
        var inventory = Assert.IsType<InventoryResponse>(inventoryBody?.Data);
        Assert.Equal(0m, inventory.Quantity);
        Assert.Null(inventory.UpdatedAtUtc);

        var transactionsResponse = await client.GetAsync("/api/inventory/transactions");
        Assert.Equal(HttpStatusCode.OK, transactionsResponse.StatusCode);
        var transactionsBody = await transactionsResponse.Content
            .ReadFromJsonAsync<ApiResponse<IReadOnlyList<StockTransactionResponse>>>();
        Assert.Empty(Assert.IsAssignableFrom<IReadOnlyList<StockTransactionResponse>>(
            transactionsBody?.Data));
    }

    [Fact]
    public async Task Cancel_DraftOrder_ReturnsCancelledOrderWithoutImportingInventory()
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(SystemRoles.Admin);
        var supplier = await CreateSupplierAsync(client);
        var product = await CreateProductAsync(client);
        var createdOrder = await CreatePurchaseOrderAsync(client, supplier.Id, product.Id);

        var response = await client.PostAsync(
            $"/api/purchase-orders/{createdOrder.Id}/cancel",
            content: null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ApiResponse<PurchaseOrderResponse>>();
        var cancelledOrder = Assert.IsType<PurchaseOrderResponse>(body?.Data);
        Assert.True(body!.Success);
        Assert.Equal(PurchaseOrderStatus.Cancelled, cancelledOrder.Status);
        Assert.Null(cancelledOrder.ConfirmedAtUtc);
        Assert.NotNull(cancelledOrder.CancelledAtUtc);

        var inventoryResponse = await client.GetAsync($"/api/inventory/products/{product.Id}");
        Assert.Equal(HttpStatusCode.OK, inventoryResponse.StatusCode);
        var inventoryBody = await inventoryResponse.Content
            .ReadFromJsonAsync<ApiResponse<InventoryResponse>>();
        var inventory = Assert.IsType<InventoryResponse>(inventoryBody?.Data);
        Assert.Equal(0m, inventory.Quantity);
        Assert.Null(inventory.UpdatedAtUtc);

        var transactionsResponse = await client.GetAsync("/api/inventory/transactions");
        Assert.Equal(HttpStatusCode.OK, transactionsResponse.StatusCode);
        var transactionsBody = await transactionsResponse.Content
            .ReadFromJsonAsync<ApiResponse<IReadOnlyList<StockTransactionResponse>>>();
        Assert.Empty(Assert.IsAssignableFrom<IReadOnlyList<StockTransactionResponse>>(
            transactionsBody?.Data));
    }

    [Fact]
    public async Task Cancel_MissingOrder_ReturnsUnifiedNotFound()
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(SystemRoles.Admin);

        var response = await client.PostAsync(
            $"/api/purchase-orders/{Guid.NewGuid()}/cancel",
            content: null);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ApiResponse<object?>>();
        Assert.NotNull(body);
        Assert.False(body.Success);
        Assert.Null(body.Data);
        Assert.Null(body.Errors);
    }

    [Fact]
    public async Task Cancel_AlreadyCancelledOrder_ReturnsUnifiedConflictAndKeepsCancelledState()
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(SystemRoles.Admin);
        var supplier = await CreateSupplierAsync(client);
        var product = await CreateProductAsync(client);
        var createdOrder = await CreatePurchaseOrderAsync(client, supplier.Id, product.Id);
        var firstResponse = await client.PostAsync(
            $"/api/purchase-orders/{createdOrder.Id}/cancel",
            content: null);
        firstResponse.EnsureSuccessStatusCode();
        var firstBody = await firstResponse.Content
            .ReadFromJsonAsync<ApiResponse<PurchaseOrderResponse>>();
        var firstCancellation = Assert.IsType<PurchaseOrderResponse>(firstBody?.Data);

        var secondResponse = await client.PostAsync(
            $"/api/purchase-orders/{createdOrder.Id}/cancel",
            content: null);

        Assert.Equal(HttpStatusCode.Conflict, secondResponse.StatusCode);
        var conflictBody = await secondResponse.Content.ReadFromJsonAsync<ApiResponse<object?>>();
        Assert.NotNull(conflictBody);
        Assert.False(conflictBody.Success);
        Assert.Null(conflictBody.Data);

        var detailResponse = await client.GetAsync($"/api/purchase-orders/{createdOrder.Id}");
        detailResponse.EnsureSuccessStatusCode();
        var detailBody = await detailResponse.Content
            .ReadFromJsonAsync<ApiResponse<PurchaseOrderResponse>>();
        var persistedOrder = Assert.IsType<PurchaseOrderResponse>(detailBody?.Data);
        Assert.Equal(PurchaseOrderStatus.Cancelled, persistedOrder.Status);
        Assert.Null(persistedOrder.ConfirmedAtUtc);
        Assert.Equal(firstCancellation.CancelledAtUtc, persistedOrder.CancelledAtUtc);

        var inventoryResponse = await client.GetAsync($"/api/inventory/products/{product.Id}");
        var inventoryBody = await inventoryResponse.Content
            .ReadFromJsonAsync<ApiResponse<InventoryResponse>>();
        var inventory = Assert.IsType<InventoryResponse>(inventoryBody?.Data);
        Assert.Equal(0m, inventory.Quantity);
        Assert.Null(inventory.UpdatedAtUtc);

        var transactionsResponse = await client.GetAsync("/api/inventory/transactions");
        var transactionsBody = await transactionsResponse.Content
            .ReadFromJsonAsync<ApiResponse<IReadOnlyList<StockTransactionResponse>>>();
        Assert.Empty(Assert.IsAssignableFrom<IReadOnlyList<StockTransactionResponse>>(
            transactionsBody?.Data));
    }

    [Fact]
    public async Task Cancel_ConfirmedOrder_ReturnsUnifiedConflictWithoutReversingInventory()
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(SystemRoles.Admin);
        var supplier = await CreateSupplierAsync(client);
        var product = await CreateProductAsync(client);
        var createdOrder = await CreatePurchaseOrderAsync(client, supplier.Id, product.Id);
        var confirmResponse = await client.PostAsync(
            $"/api/purchase-orders/{createdOrder.Id}/confirm",
            content: null);
        confirmResponse.EnsureSuccessStatusCode();
        var confirmBody = await confirmResponse.Content
            .ReadFromJsonAsync<ApiResponse<PurchaseOrderResponse>>();
        var confirmedOrder = Assert.IsType<PurchaseOrderResponse>(confirmBody?.Data);

        var response = await client.PostAsync(
            $"/api/purchase-orders/{createdOrder.Id}/cancel",
            content: null);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ApiResponse<object?>>();
        Assert.NotNull(body);
        Assert.False(body.Success);
        Assert.Null(body.Data);

        var detailResponse = await client.GetAsync($"/api/purchase-orders/{createdOrder.Id}");
        detailResponse.EnsureSuccessStatusCode();
        var detailBody = await detailResponse.Content
            .ReadFromJsonAsync<ApiResponse<PurchaseOrderResponse>>();
        var persistedOrder = Assert.IsType<PurchaseOrderResponse>(detailBody?.Data);
        Assert.Equal(PurchaseOrderStatus.Confirmed, persistedOrder.Status);
        Assert.Equal(confirmedOrder.ConfirmedAtUtc, persistedOrder.ConfirmedAtUtc);
        Assert.Null(persistedOrder.CancelledAtUtc);

        var inventoryResponse = await client.GetAsync($"/api/inventory/products/{product.Id}");
        var inventoryBody = await inventoryResponse.Content
            .ReadFromJsonAsync<ApiResponse<InventoryResponse>>();
        Assert.Equal(2m, Assert.IsType<InventoryResponse>(inventoryBody?.Data).Quantity);

        var transactionsResponse = await client.GetAsync("/api/inventory/transactions");
        var transactionsBody = await transactionsResponse.Content
            .ReadFromJsonAsync<ApiResponse<IReadOnlyList<StockTransactionResponse>>>();
        var transaction = Assert.Single(
            Assert.IsAssignableFrom<IReadOnlyList<StockTransactionResponse>>(transactionsBody?.Data));
        Assert.Equal(StockTransactionType.Import, transaction.Type);
        Assert.Equal(2m, transaction.Quantity);
        Assert.Equal("PURCHASE_ORDER", transaction.ReferenceType);
        Assert.Equal(createdOrder.Id, transaction.ReferenceId);
    }

    [Fact]
    public async Task Confirm_MissingOrder_ReturnsUnifiedNotFound()
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(SystemRoles.Admin);

        var response = await client.PostAsync(
            $"/api/purchase-orders/{Guid.NewGuid()}/confirm",
            content: null);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ApiResponse<object?>>();
        Assert.NotNull(body);
        Assert.False(body.Success);
        Assert.Null(body.Data);
        Assert.Null(body.Errors);
    }

    [Fact]
    public async Task Create_MissingSupplier_ReturnsUnifiedNotFoundWithoutPersistingOrder()
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(SystemRoles.Admin);
        var product = await CreateProductAsync(client);
        var request = new CreatePurchaseOrderRequest(
            Guid.NewGuid(),
            [new CreatePurchaseOrderItemRequest(product.Id, 2, 12.50m)]);

        var response = await client.PostAsJsonAsync("/api/purchase-orders", request);

        await AssertUnifiedNotFoundAsync(response);
        await AssertNoPurchaseOrdersOrStockTransactionsAsync(client);
    }

    [Fact]
    public async Task Create_InactiveSupplier_ReturnsUnifiedNotFoundWithoutPersistingOrder()
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(SystemRoles.Admin);
        var supplier = await CreateSupplierAsync(client);
        var product = await CreateProductAsync(client);
        var deactivationResponse = await client.DeleteAsync($"/api/suppliers/{supplier.Id}");
        deactivationResponse.EnsureSuccessStatusCode();
        var request = new CreatePurchaseOrderRequest(
            supplier.Id,
            [new CreatePurchaseOrderItemRequest(product.Id, 2, 12.50m)]);

        var response = await client.PostAsJsonAsync("/api/purchase-orders", request);

        await AssertUnifiedNotFoundAsync(response);
        await AssertNoPurchaseOrdersOrStockTransactionsAsync(client);
    }

    [Fact]
    public async Task Create_MissingProduct_ReturnsUnifiedNotFoundWithoutPersistingOrder()
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(SystemRoles.Admin);
        var supplier = await CreateSupplierAsync(client);
        var request = new CreatePurchaseOrderRequest(
            supplier.Id,
            [new CreatePurchaseOrderItemRequest(Guid.NewGuid(), 2, 12.50m)]);

        var response = await client.PostAsJsonAsync("/api/purchase-orders", request);

        await AssertUnifiedNotFoundAsync(response);
        await AssertNoPurchaseOrdersOrStockTransactionsAsync(client);
    }

    [Fact]
    public async Task Create_InactiveProduct_ReturnsUnifiedNotFoundWithoutPersistingOrder()
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(SystemRoles.Admin);
        var supplier = await CreateSupplierAsync(client);
        var product = await CreateProductAsync(client);
        var deactivationResponse = await client.DeleteAsync($"/api/products/{product.Id}");
        deactivationResponse.EnsureSuccessStatusCode();
        var request = new CreatePurchaseOrderRequest(
            supplier.Id,
            [new CreatePurchaseOrderItemRequest(product.Id, 2, 12.50m)]);

        var response = await client.PostAsJsonAsync("/api/purchase-orders", request);

        await AssertUnifiedNotFoundAsync(response);
        await AssertNoPurchaseOrdersOrStockTransactionsAsync(client);
    }

    [Fact]
    public async Task Create_NullItem_ReturnsUnifiedBadRequest()
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(SystemRoles.Admin);
        var supplier = await CreateSupplierAsync(client);
        var json = $$"""
            {
              "supplierId": "{{supplier.Id}}",
              "items": [null]
            }
            """;

        var response = await client.PostAsync(
            "/api/purchase-orders",
            new StringContent(json, Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ApiResponse<object?>>();
        Assert.NotNull(body);
        Assert.False(body.Success);
        Assert.Null(body.Data);
        Assert.Contains(body.Errors!.Keys, key =>
            key.Contains("Items[0]", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Create_MalformedJson_ReturnsUnifiedBadRequest()
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(SystemRoles.Admin);
        const string malformedJson = """
            {
              "supplierId": "not-finished",
              "items": [
            """;

        var response = await client.PostAsync(
            "/api/purchase-orders",
            new StringContent(malformedJson, Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ApiResponse<object?>>();
        Assert.NotNull(body);
        Assert.False(body.Success);
        Assert.Null(body.Data);
        Assert.NotEmpty(body.Errors!);
    }

    [Fact]
    public async Task Create_DuplicateProduct_ReturnsUnifiedBadRequest()
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(SystemRoles.Admin);
        var supplier = await CreateSupplierAsync(client);
        var product = await CreateProductAsync(client);
        var request = new CreatePurchaseOrderRequest(
            supplier.Id,
            [
                new CreatePurchaseOrderItemRequest(product.Id, 1, 10),
                new CreatePurchaseOrderItemRequest(product.Id, 2, 12.50m)
            ]);

        var response = await client.PostAsJsonAsync("/api/purchase-orders", request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ApiResponse<object?>>();
        Assert.NotNull(body);
        Assert.False(body.Success);
        Assert.Null(body.Data);
        Assert.Contains(nameof(CreatePurchaseOrderRequest.Items), body.Errors!.Keys);
    }

    [Fact]
    public async Task Create_InvalidNumericJsonValue_ReturnsUnifiedBadRequest()
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(SystemRoles.Admin);
        var supplier = await CreateSupplierAsync(client);
        var product = await CreateProductAsync(client);
        var json = $$"""
            {
              "supplierId": "{{supplier.Id}}",
              "items": [
                {
                  "productId": "{{product.Id}}",
                  "quantity": "two",
                  "unitPrice": 12.50
                }
              ]
            }
            """;

        var response = await client.PostAsync(
            "/api/purchase-orders",
            new StringContent(json, Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ApiResponse<object?>>();
        Assert.NotNull(body);
        Assert.False(body.Success);
        Assert.Null(body.Data);
        Assert.Contains(body.Errors!.Keys, key =>
            key.Contains("quantity", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Create_MissingItems_ReturnsUnifiedBadRequest()
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(SystemRoles.Admin);
        var supplier = await CreateSupplierAsync(client);

        var response = await client.PostAsJsonAsync(
            "/api/purchase-orders",
            new CreatePurchaseOrderRequest(supplier.Id, null));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ApiResponse<object?>>();
        Assert.NotNull(body);
        Assert.False(body.Success);
        Assert.Null(body.Data);
        Assert.Contains(nameof(CreatePurchaseOrderRequest.Items), body.Errors!.Keys);
    }

    [Fact]
    public async Task GetById_MissingOrder_ReturnsUnifiedNotFound()
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(SystemRoles.Admin);

        var response = await client.GetAsync($"/api/purchase-orders/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ApiResponse<object?>>();
        Assert.NotNull(body);
        Assert.False(body.Success);
        Assert.Null(body.Data);
        Assert.Null(body.Errors);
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

    private static async Task AssertNoPurchaseOrdersOrStockTransactionsAsync(HttpClient client)
    {
        var ordersResponse = await client.GetAsync("/api/purchase-orders");
        ordersResponse.EnsureSuccessStatusCode();
        var ordersBody = await ordersResponse.Content
            .ReadFromJsonAsync<ApiResponse<PaginatedResponse<PurchaseOrderResponse>>>();
        Assert.Empty(Assert.IsType<PaginatedResponse<PurchaseOrderResponse>>(
            ordersBody?.Data).Items);

        var transactionsResponse = await client.GetAsync("/api/inventory/transactions");
        transactionsResponse.EnsureSuccessStatusCode();
        var transactionsBody = await transactionsResponse.Content
            .ReadFromJsonAsync<ApiResponse<IReadOnlyList<StockTransactionResponse>>>();
        Assert.Empty(Assert.IsAssignableFrom<IReadOnlyList<StockTransactionResponse>>(
            transactionsBody?.Data));
    }

    private static async Task<PurchaseOrderResponse> CreatePurchaseOrderAsync(
        HttpClient client,
        Guid supplierId,
        Guid productId)
    {
        var response = await client.PostAsJsonAsync(
            "/api/purchase-orders",
            new CreatePurchaseOrderRequest(
                supplierId,
                [new CreatePurchaseOrderItemRequest(productId, 2, 12.50m)]));
        response.EnsureSuccessStatusCode();

        var body = await response.Content.ReadFromJsonAsync<ApiResponse<PurchaseOrderResponse>>();
        return Assert.IsType<PurchaseOrderResponse>(body?.Data);
    }

    private static async Task<SupplierResponse> CreateSupplierAsync(HttpClient client)
    {
        var response = await client.PostAsJsonAsync(
            "/api/suppliers",
            new CreateSupplierRequest(
                $"Supplier {Guid.NewGuid():N}",
                null,
                null,
                null));
        response.EnsureSuccessStatusCode();

        var body = await response.Content.ReadFromJsonAsync<ApiResponse<SupplierResponse>>();
        return Assert.IsType<SupplierResponse>(body?.Data);
    }

    private static Task<ProductResponse> CreateProductAsync(HttpClient client) =>
        CreateProductAsync(client, $"Product {Guid.NewGuid():N}");

    private static async Task<ProductResponse> CreateProductAsync(
        HttpClient client,
        string productName)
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
                15,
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
