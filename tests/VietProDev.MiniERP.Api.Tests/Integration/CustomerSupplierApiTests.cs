using System.Net;
using System.Net.Http.Json;
using VietProDev.MiniERP.Api.Common.Pagination;
using VietProDev.MiniERP.Api.Common.Authorization;
using VietProDev.MiniERP.Api.Common.Responses;
using VietProDev.MiniERP.Api.Features.Customers.Dtos;
using VietProDev.MiniERP.Api.Features.Suppliers.Dtos;

namespace VietProDev.MiniERP.Api.Tests.Integration;

public sealed class CustomerSupplierApiTests
{
    [Fact]
    public async Task GetCustomers_QueryBindsSearchAndPaginationMetadata()
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(SystemRoles.Admin);
        var expected = await CreateCustomerAsync(client, "Alpha Retail", "0902100001");
        await CreateCustomerAsync(client, "Beta Retail", "0902100002");

        var response = await client.GetAsync("/api/customers?search=alpha&page=1&limit=1");
        response.EnsureSuccessStatusCode();

        var body = await response.Content
            .ReadFromJsonAsync<ApiResponse<PaginatedResponse<CustomerResponse>>>();
        var page = Assert.IsType<PaginatedResponse<CustomerResponse>>(body?.Data);
        Assert.Equal([expected.Id], page.Items.Select(item => item.Id));
        Assert.Equal(1, page.Page);
        Assert.Equal(1, page.Limit);
        Assert.Equal(1, page.TotalItems);
        Assert.Equal(1, page.TotalPages);
    }

    [Theory]
    [InlineData("page=0")]
    [InlineData("limit=101")]
    public async Task GetCustomers_InvalidPagination_ReturnsUnifiedBadRequest(string query)
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(SystemRoles.Admin);

        var response = await client.GetAsync($"/api/customers?{query}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ApiResponse<object?>>();
        Assert.NotNull(body);
        Assert.False(body.Success);
        Assert.Null(body.Data);
        Assert.NotNull(body.Errors);
    }

    [Fact]
    public async Task CreateCustomer_InvalidEmail_ReturnsBadRequest()
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(SystemRoles.Admin);

        var response = await client.PostAsJsonAsync(
            "/api/customers",
            new CreateCustomerRequest("Customer One", "invalid-email", null, null));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        var body = await response.Content.ReadFromJsonAsync<ApiResponse<object?>>();
        Assert.NotNull(body);
        Assert.False(body.Success);
        Assert.Null(body.Data);
        Assert.Contains(nameof(CreateCustomerRequest.Email), body.Errors!.Keys);
    }

    [Fact]
    public async Task CreateCustomer_DuplicatePhone_ReturnsConflict()
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(SystemRoles.Admin);
        const string phone = "0902000001";

        var firstResponse = await client.PostAsJsonAsync(
            "/api/customers",
            new CreateCustomerRequest("Customer One", null, phone, null));
        firstResponse.EnsureSuccessStatusCode();

        var response = await client.PostAsJsonAsync(
            "/api/customers",
            new CreateCustomerRequest("Customer Two", null, phone, null));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);

        var body = await response.Content.ReadFromJsonAsync<ApiResponse<object?>>();
        Assert.NotNull(body);
        Assert.False(body.Success);
        Assert.Null(body.Data);
        Assert.Contains(nameof(CreateCustomerRequest.Phone), body.Errors!.Keys);
    }

    [Fact]
    public async Task DeleteCustomer_ReferencedBySalesOrder_ReturnsConflict()
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(SystemRoles.Admin);
        var customer = await CreateCustomerAsync(client, "Customer One", "0902000002");
        await factory.AddSalesOrderAsync(customer.Id);

        var response = await client.DeleteAsync($"/api/customers/{customer.Id}");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);

        var body = await response.Content.ReadFromJsonAsync<ApiResponse<object?>>();
        Assert.NotNull(body);
        Assert.False(body.Success);
        Assert.Null(body.Data);
    }

    [Fact]
    public async Task DeleteCustomer_UnreferencedCustomer_RemovesCustomerFromActiveList()
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(SystemRoles.Admin);
        var customer = await CreateCustomerAsync(client, "Customer One", "0902000003");

        var deleteResponse = await client.DeleteAsync($"/api/customers/{customer.Id}");
        Assert.Equal(HttpStatusCode.OK, deleteResponse.StatusCode);

        var list = await GetCustomersAsync(client);
        Assert.DoesNotContain(list, item => item.Id == customer.Id);

        var detailResponse = await client.GetAsync($"/api/customers/{customer.Id}");
        Assert.Equal(HttpStatusCode.NotFound, detailResponse.StatusCode);
    }

    [Fact]
    public async Task CreateSupplier_InvalidEmail_ReturnsBadRequest()
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(SystemRoles.Admin);

        var response = await client.PostAsJsonAsync(
            "/api/suppliers",
            new CreateSupplierRequest("Supplier One", "invalid-email", null, null));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        var body = await response.Content.ReadFromJsonAsync<ApiResponse<object?>>();
        Assert.NotNull(body);
        Assert.False(body.Success);
        Assert.Null(body.Data);
        Assert.Contains(nameof(CreateSupplierRequest.Email), body.Errors!.Keys);
    }

    [Fact]
    public async Task CreateSupplier_DuplicatePhone_ReturnsConflict()
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(SystemRoles.Admin);
        const string phone = "0912000001";

        var firstResponse = await client.PostAsJsonAsync(
            "/api/suppliers",
            new CreateSupplierRequest("Supplier One", null, phone, null));
        firstResponse.EnsureSuccessStatusCode();

        var response = await client.PostAsJsonAsync(
            "/api/suppliers",
            new CreateSupplierRequest("Supplier Two", null, phone, null));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);

        var body = await response.Content.ReadFromJsonAsync<ApiResponse<object?>>();
        Assert.NotNull(body);
        Assert.False(body.Success);
        Assert.Null(body.Data);
        Assert.Contains(nameof(CreateSupplierRequest.Phone), body.Errors!.Keys);
    }

    [Fact]
    public async Task DeleteSupplier_ReferencedByPurchaseOrder_ReturnsConflict()
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(SystemRoles.Admin);
        var supplier = await CreateSupplierAsync(client, "Supplier One", "0912000002");
        await factory.AddPurchaseOrderAsync(supplier.Id);

        var response = await client.DeleteAsync($"/api/suppliers/{supplier.Id}");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);

        var body = await response.Content.ReadFromJsonAsync<ApiResponse<object?>>();
        Assert.NotNull(body);
        Assert.False(body.Success);
        Assert.Null(body.Data);
    }

    [Fact]
    public async Task DeleteSupplier_UnreferencedSupplier_RemovesSupplierFromActiveList()
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(SystemRoles.Admin);
        var supplier = await CreateSupplierAsync(client, "Supplier One", "0912000003");

        var deleteResponse = await client.DeleteAsync($"/api/suppliers/{supplier.Id}");
        Assert.Equal(HttpStatusCode.OK, deleteResponse.StatusCode);

        var list = await GetSuppliersAsync(client);
        Assert.DoesNotContain(list, item => item.Id == supplier.Id);

        var detailResponse = await client.GetAsync($"/api/suppliers/{supplier.Id}");
        Assert.Equal(HttpStatusCode.NotFound, detailResponse.StatusCode);
    }

    private static async Task<CustomerResponse> CreateCustomerAsync(
        HttpClient client,
        string name,
        string phone)
    {
        var response = await client.PostAsJsonAsync(
            "/api/customers",
            new CreateCustomerRequest(name, null, phone, null));
        response.EnsureSuccessStatusCode();

        var body = await response.Content.ReadFromJsonAsync<ApiResponse<CustomerResponse>>();
        return Assert.IsType<CustomerResponse>(body?.Data);
    }

    private static async Task<IReadOnlyList<CustomerResponse>> GetCustomersAsync(HttpClient client)
    {
        var response = await client.GetAsync("/api/customers");
        response.EnsureSuccessStatusCode();

        var body = await response.Content
            .ReadFromJsonAsync<ApiResponse<PaginatedResponse<CustomerResponse>>>();
        return Assert.IsType<PaginatedResponse<CustomerResponse>>(body?.Data).Items;
    }

    private static async Task<SupplierResponse> CreateSupplierAsync(
        HttpClient client,
        string name,
        string phone)
    {
        var response = await client.PostAsJsonAsync(
            "/api/suppliers",
            new CreateSupplierRequest(name, null, phone, null));
        response.EnsureSuccessStatusCode();

        var body = await response.Content.ReadFromJsonAsync<ApiResponse<SupplierResponse>>();
        return Assert.IsType<SupplierResponse>(body?.Data);
    }

    private static async Task<IReadOnlyList<SupplierResponse>> GetSuppliersAsync(HttpClient client)
    {
        var response = await client.GetAsync("/api/suppliers");
        response.EnsureSuccessStatusCode();

        var body = await response.Content
            .ReadFromJsonAsync<ApiResponse<IReadOnlyList<SupplierResponse>>>();
        return Assert.IsAssignableFrom<IReadOnlyList<SupplierResponse>>(body?.Data);
    }
}
