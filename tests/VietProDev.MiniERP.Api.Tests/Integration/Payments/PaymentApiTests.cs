using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using VietProDev.MiniERP.Api.Common.Authorization;
using VietProDev.MiniERP.Api.Common.Responses;
using VietProDev.MiniERP.Api.Data;
using VietProDev.MiniERP.Api.Data.Entities;
using VietProDev.MiniERP.Api.Features.Payments.Dtos;
using VietProDev.MiniERP.Api.Features.SalesOrders.Dtos;

namespace VietProDev.MiniERP.Api.Tests.Integration.Payments;

public sealed class PaymentApiTests
{
    [Theory]
    [InlineData("GET", false)]
    [InlineData("GET", true)]
    [InlineData("POST", false)]
    public async Task PaymentEndpoint_WithoutToken_ReturnsUnifiedUnauthorized(
        string method,
        bool includePaymentId)
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateClient();
        var salesOrderId = Guid.NewGuid();
        using var request = new HttpRequestMessage(
            new HttpMethod(method),
            includePaymentId
                ? PaymentUrl(salesOrderId, Guid.NewGuid())
                : PaymentsUrl(salesOrderId));

        if (method == "POST")
        {
            request.Content = JsonContent.Create(CreateRequest(25));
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
    [InlineData(SystemRoles.Manager)]
    [InlineData(SystemRoles.Staff)]
    public async Task Create_DisallowedRole_ReturnsUnifiedForbidden(string role)
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(role);

        var response = await client.PostAsJsonAsync(
            PaymentsUrl(Guid.NewGuid()),
            CreateRequest(25));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ApiResponse<object?>>();
        Assert.NotNull(body);
        Assert.False(body.Success);
        Assert.Null(body.Data);
        Assert.Equal("You do not have permission to access this resource.", body.Message);
    }

    [Theory]
    [InlineData(SystemRoles.Staff)]
    public async Task GetAll_DisallowedRole_ReturnsUnifiedForbidden(string role)
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(role);

        var response = await client.GetAsync(PaymentsUrl(Guid.NewGuid()));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Theory]
    [InlineData(SystemRoles.Admin)]
    [InlineData(SystemRoles.Accountant)]
    public async Task Create_AllowedRole_ReachesBusinessEndpoint(string role)
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(role);

        var response = await client.PostAsJsonAsync(
            PaymentsUrl(Guid.NewGuid()),
            CreateRequest(25));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Theory]
    [InlineData(SystemRoles.Admin)]
    [InlineData(SystemRoles.Manager)]
    [InlineData(SystemRoles.Accountant)]
    public async Task GetAll_AllowedRole_ReachesBusinessEndpoint(string role)
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(role);

        var response = await client.GetAsync(PaymentsUrl(Guid.NewGuid()));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Create_ValidPartialPayment_ReturnsCreatedAndPersistsPartialStatus()
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(SystemRoles.Admin);
        var order = await SeedSalesOrderAsync(factory, totalAmount: 100);
        var request = CreateRequest(
            40,
            PaymentMethod.BankTransfer,
            "  REF-001  ",
            "  First installment  ");

        var response = await client.PostAsJsonAsync(PaymentsUrl(order.Id), request);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ApiResponse<PaymentResponse>>();
        Assert.NotNull(body);
        Assert.True(body.Success);
        Assert.Null(body.Errors);
        var payment = Assert.IsType<PaymentResponse>(body.Data);
        Assert.Equal(
            PaymentUrl(order.Id, payment.Id),
            response.Headers.Location?.AbsolutePath);
        Assert.Equal(order.Id, payment.SalesOrderId);
        Assert.Equal(40, payment.Amount);
        Assert.Equal(PaymentMethod.BankTransfer, payment.Method);
        Assert.Equal("REF-001", payment.ReferenceNumber);
        Assert.Equal("First installment", payment.Note);
        await AssertPersistedStateAsync(factory, order.Id, PaymentStatus.Partial, 40, 1);
    }

    [Fact]
    public async Task Create_ExactRemainingPayment_TransitionsPartialOrderToPaidAndIsVisibleThroughApi()
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(SystemRoles.Admin);
        var order = await SeedSalesOrderAsync(factory, totalAmount: 100);

        var firstResponse = await client.PostAsJsonAsync(
            PaymentsUrl(order.Id),
            CreateRequest(30));
        var finalResponse = await client.PostAsJsonAsync(
            PaymentsUrl(order.Id),
            CreateRequest(70, PaymentMethod.Other));
        var orderResponse = await client.GetAsync($"/api/sales-orders/{order.Id}");

        Assert.Equal(HttpStatusCode.Created, firstResponse.StatusCode);
        Assert.Equal(HttpStatusCode.Created, finalResponse.StatusCode);
        Assert.Equal(HttpStatusCode.OK, orderResponse.StatusCode);
        var orderBody = await orderResponse.Content
            .ReadFromJsonAsync<ApiResponse<SalesOrderResponse>>();
        var salesOrder = Assert.IsType<SalesOrderResponse>(orderBody?.Data);
        Assert.Equal(PaymentStatus.Paid, salesOrder.PaymentStatus);
        await AssertPersistedStateAsync(factory, order.Id, PaymentStatus.Paid, 100, 2);
    }

    [Fact]
    public async Task GetAll_ExistingPayments_ReturnsUnifiedStableOrderedList()
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(SystemRoles.Admin);
        var order = await SeedSalesOrderAsync(factory, totalAmount: 100);
        var firstCreateResponse = await client.PostAsJsonAsync(
            PaymentsUrl(order.Id),
            CreateRequest(25, PaymentMethod.Cash, "REF-001"));
        var secondCreateResponse = await client.PostAsJsonAsync(
            PaymentsUrl(order.Id),
            CreateRequest(25, PaymentMethod.BankTransfer, "REF-002"));
        var firstPayment = await ReadPaymentAsync(firstCreateResponse);
        var secondPayment = await ReadPaymentAsync(secondCreateResponse);

        var response = await client.GetAsync(PaymentsUrl(order.Id));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content
            .ReadFromJsonAsync<ApiResponse<IReadOnlyList<PaymentResponse>>>();
        Assert.NotNull(body);
        Assert.True(body.Success);
        Assert.Null(body.Errors);
        var payments = Assert.IsAssignableFrom<IReadOnlyList<PaymentResponse>>(body.Data);
        Assert.Equal([firstPayment.Id, secondPayment.Id], payments.Select(payment => payment.Id));
        Assert.Equal(["REF-001", "REF-002"], payments.Select(payment => payment.ReferenceNumber));
    }

    [Fact]
    public async Task GetById_ExistingPayment_ReturnsUnifiedPayment()
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(SystemRoles.Admin);
        var order = await SeedSalesOrderAsync(factory, totalAmount: 100);
        var createResponse = await client.PostAsJsonAsync(
            PaymentsUrl(order.Id),
            CreateRequest(25, PaymentMethod.BankTransfer, "REF-001"));
        var createdPayment = await ReadPaymentAsync(createResponse);

        var response = await client.GetAsync(PaymentUrl(order.Id, createdPayment.Id));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ApiResponse<PaymentResponse>>();
        Assert.NotNull(body);
        Assert.True(body.Success);
        Assert.Null(body.Errors);
        var payment = Assert.IsType<PaymentResponse>(body.Data);
        Assert.Equal(createdPayment, payment);
    }

    [Fact]
    public async Task GetById_MissingPaymentOrWrongOrder_ReturnsUnifiedNotFound()
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(SystemRoles.Admin);
        var order = await SeedSalesOrderAsync(factory, totalAmount: 100);
        var createResponse = await client.PostAsJsonAsync(
            PaymentsUrl(order.Id),
            CreateRequest(25));
        var createdPayment = await ReadPaymentAsync(createResponse);

        var missingPaymentResponse = await client.GetAsync(
            PaymentUrl(order.Id, Guid.NewGuid()));
        var wrongOrderResponse = await client.GetAsync(
            PaymentUrl(Guid.NewGuid(), createdPayment.Id));

        await AssertUnifiedFailureAsync(missingPaymentResponse, HttpStatusCode.NotFound);
        await AssertUnifiedFailureAsync(wrongOrderResponse, HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task GetAll_OrderWithoutPayments_ReturnsUnifiedEmptyList()
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(SystemRoles.Admin);
        var order = await SeedSalesOrderAsync(factory);

        var response = await client.GetAsync(PaymentsUrl(order.Id));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content
            .ReadFromJsonAsync<ApiResponse<IReadOnlyList<PaymentResponse>>>();
        Assert.NotNull(body);
        Assert.True(body.Success);
        Assert.Empty(Assert.IsAssignableFrom<IReadOnlyList<PaymentResponse>>(body.Data));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task Create_NonPositiveAmount_ReturnsUnifiedBadRequestWithoutPersistingPayment(
        decimal amount)
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(SystemRoles.Admin);
        var order = await SeedSalesOrderAsync(factory);

        var response = await client.PostAsJsonAsync(PaymentsUrl(order.Id), CreateRequest(amount));

        await AssertUnifiedBadRequestAsync(response, nameof(CreatePaymentRequest.Amount));
        await AssertPersistedStateAsync(factory, order.Id, PaymentStatus.Unpaid, 0, 0);
    }

    [Fact]
    public async Task Create_InvalidMethod_ReturnsUnifiedBadRequestWithoutPersistingPayment()
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(SystemRoles.Admin);
        var order = await SeedSalesOrderAsync(factory);

        var response = await client.PostAsJsonAsync(
            PaymentsUrl(order.Id),
            CreateRequest(25, (PaymentMethod)999));

        await AssertUnifiedBadRequestAsync(response, nameof(CreatePaymentRequest.Method));
        await AssertPersistedStateAsync(factory, order.Id, PaymentStatus.Unpaid, 0, 0);
    }

    [Fact]
    public async Task Create_AmountExceedsScale_ReturnsUnifiedBadRequestWithoutPersistingPayment()
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(SystemRoles.Admin);
        var order = await SeedSalesOrderAsync(factory);

        var response = await client.PostAsJsonAsync(
            PaymentsUrl(order.Id),
            CreateRequest(1.001m));

        await AssertUnifiedBadRequestAsync(response, nameof(CreatePaymentRequest.Amount));
        await AssertPersistedStateAsync(factory, order.Id, PaymentStatus.Unpaid, 0, 0);
    }

    [Fact]
    public async Task Create_OptionalTextExceedsLimits_ReturnsUnifiedBadRequestWithoutPersistingPayment()
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(SystemRoles.Admin);
        var order = await SeedSalesOrderAsync(factory);

        var response = await client.PostAsJsonAsync(
            PaymentsUrl(order.Id),
            CreateRequest(
                25,
                referenceNumber: new string('r', 101),
                note: new string('n', 501)));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ApiResponse<object?>>();
        Assert.NotNull(body);
        Assert.False(body.Success);
        Assert.Null(body.Data);
        Assert.Contains(nameof(CreatePaymentRequest.ReferenceNumber), body.Errors!.Keys);
        Assert.Contains(nameof(CreatePaymentRequest.Note), body.Errors.Keys);
        await AssertPersistedStateAsync(factory, order.Id, PaymentStatus.Unpaid, 0, 0);
    }

    [Fact]
    public async Task Create_NullPayload_ReturnsUnifiedBadRequestWithoutPersistingPayment()
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(SystemRoles.Admin);
        var order = await SeedSalesOrderAsync(factory);

        using var request = new HttpRequestMessage(HttpMethod.Post, PaymentsUrl(order.Id))
        {
            Content = JsonContent.Create<object?>(null)
        };

        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ApiResponse<object?>>();
        Assert.NotNull(body);
        Assert.False(body.Success);
        Assert.Null(body.Data);
        Assert.NotNull(body.Errors);
        Assert.NotEmpty(body.Errors);
        await AssertPersistedStateAsync(factory, order.Id, PaymentStatus.Unpaid, 0, 0);
    }

    [Fact]
    public async Task Create_MissingOrder_ReturnsUnifiedNotFound()
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(SystemRoles.Admin);

        var response = await client.PostAsJsonAsync(
            PaymentsUrl(Guid.NewGuid()),
            CreateRequest(25));

        await AssertUnifiedFailureAsync(response, HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task GetAll_MissingOrder_ReturnsUnifiedNotFound()
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(SystemRoles.Admin);

        var response = await client.GetAsync(PaymentsUrl(Guid.NewGuid()));

        await AssertUnifiedFailureAsync(response, HttpStatusCode.NotFound);
    }

    [Theory]
    [InlineData(SalesOrderStatus.Draft)]
    [InlineData(SalesOrderStatus.Cancelled)]
    public async Task Create_NonConfirmedOrder_ReturnsUnifiedConflictWithoutPersistingPayment(
        SalesOrderStatus status)
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(SystemRoles.Admin);
        var order = await SeedSalesOrderAsync(factory, status: status);

        var response = await client.PostAsJsonAsync(PaymentsUrl(order.Id), CreateRequest(25));

        await AssertUnifiedFailureAsync(response, HttpStatusCode.Conflict);
        await AssertPersistedStateAsync(factory, order.Id, PaymentStatus.Unpaid, 0, 0);
    }

    [Fact]
    public async Task Create_Overpayment_ReturnsUnifiedConflictAndPreservesExistingState()
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(SystemRoles.Admin);
        var order = await SeedSalesOrderAsync(factory, totalAmount: 100);
        var firstResponse = await client.PostAsJsonAsync(
            PaymentsUrl(order.Id),
            CreateRequest(80));
        firstResponse.EnsureSuccessStatusCode();

        var response = await client.PostAsJsonAsync(PaymentsUrl(order.Id), CreateRequest(21));

        await AssertUnifiedFailureAsync(response, HttpStatusCode.Conflict);
        await AssertPersistedStateAsync(factory, order.Id, PaymentStatus.Partial, 80, 1);
    }

    [Fact]
    public async Task Create_FullyPaidOrder_ReturnsUnifiedConflictWithoutAdditionalPayment()
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateAuthenticatedClient(SystemRoles.Admin);
        var order = await SeedSalesOrderAsync(factory, totalAmount: 100);
        var firstResponse = await client.PostAsJsonAsync(
            PaymentsUrl(order.Id),
            CreateRequest(100));
        firstResponse.EnsureSuccessStatusCode();

        var response = await client.PostAsJsonAsync(PaymentsUrl(order.Id), CreateRequest(1));

        await AssertUnifiedFailureAsync(response, HttpStatusCode.Conflict);
        await AssertPersistedStateAsync(factory, order.Id, PaymentStatus.Paid, 100, 1);
    }

    private static string PaymentsUrl(Guid salesOrderId) =>
        $"/api/sales-orders/{salesOrderId}/payments";

    private static string PaymentUrl(Guid salesOrderId, Guid paymentId) =>
        $"{PaymentsUrl(salesOrderId)}/{paymentId}";

    private static CreatePaymentRequest CreateRequest(
        decimal amount,
        PaymentMethod method = PaymentMethod.Cash,
        string? referenceNumber = "PAY-001",
        string? note = "Customer payment") =>
        new(amount, method, referenceNumber, note);

    private static async Task<PaymentResponse> ReadPaymentAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ApiResponse<PaymentResponse>>();
        return Assert.IsType<PaymentResponse>(body?.Data);
    }

    private static async Task AssertUnifiedBadRequestAsync(
        HttpResponseMessage response,
        string expectedErrorKey)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ApiResponse<object?>>();
        Assert.NotNull(body);
        Assert.False(body.Success);
        Assert.Null(body.Data);
        Assert.Contains(expectedErrorKey, body.Errors!.Keys);
    }

    private static async Task AssertUnifiedFailureAsync(
        HttpResponseMessage response,
        HttpStatusCode expectedStatusCode)
    {
        Assert.Equal(expectedStatusCode, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ApiResponse<object?>>();
        Assert.NotNull(body);
        Assert.False(body.Success);
        Assert.Null(body.Data);
        Assert.Null(body.Errors);
    }

    private static async Task AssertPersistedStateAsync(
        MiniErpApiFactory factory,
        Guid salesOrderId,
        PaymentStatus expectedStatus,
        decimal expectedPaidAmount,
        int expectedPaymentCount)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var order = await dbContext.SalesOrders
            .AsNoTracking()
            .SingleAsync(salesOrder => salesOrder.Id == salesOrderId);
        var payments = await dbContext.Payments
            .AsNoTracking()
            .Where(payment => payment.SalesOrderId == salesOrderId)
            .ToListAsync();

        Assert.Equal(expectedStatus, order.PaymentStatus);
        Assert.Equal(expectedPaymentCount, payments.Count);
        Assert.Equal(expectedPaidAmount, payments.Sum(payment => payment.Amount));
    }

    private static async Task<SalesOrder> SeedSalesOrderAsync(
        MiniErpApiFactory factory,
        decimal totalAmount = 100,
        SalesOrderStatus status = SalesOrderStatus.Confirmed)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var now = DateTimeOffset.UtcNow.AddMinutes(-1);
        var customer = new Customer
        {
            Id = Guid.NewGuid(),
            Name = $"Payment Customer {Guid.NewGuid():N}",
            IsActive = true,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };
        var order = new SalesOrder
        {
            Id = Guid.NewGuid(),
            OrderNumber = $"SO-PAYMENT-{Guid.NewGuid():N}",
            CustomerId = customer.Id,
            Status = status,
            PaymentStatus = PaymentStatus.Unpaid,
            TotalAmount = totalAmount,
            OrderedAtUtc = now,
            ConfirmedAtUtc = status == SalesOrderStatus.Confirmed ? now : null,
            CancelledAtUtc = status == SalesOrderStatus.Cancelled ? now : null,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };

        dbContext.Customers.Add(customer);
        dbContext.SalesOrders.Add(order);
        await dbContext.SaveChangesAsync();
        return order;
    }
}
