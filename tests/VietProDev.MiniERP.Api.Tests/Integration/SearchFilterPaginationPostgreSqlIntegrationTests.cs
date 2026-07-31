using Microsoft.EntityFrameworkCore;
using Npgsql;
using VietProDev.MiniERP.Api.Data;
using VietProDev.MiniERP.Api.Data.Entities;
using VietProDev.MiniERP.Api.Features.Customers;
using VietProDev.MiniERP.Api.Features.Customers.Dtos;
using VietProDev.MiniERP.Api.Features.Products;
using VietProDev.MiniERP.Api.Features.Products.Dtos;
using VietProDev.MiniERP.Api.Features.PurchaseOrders;
using VietProDev.MiniERP.Api.Features.PurchaseOrders.Dtos;
using VietProDev.MiniERP.Api.Features.SalesOrders;
using VietProDev.MiniERP.Api.Features.SalesOrders.Dtos;

namespace VietProDev.MiniERP.Api.Tests.Integration;

public sealed class SearchFilterPaginationPostgreSqlIntegrationTests
{
    private const string ConnectionStringEnvironmentVariable =
        "InventoryIntegrationTests__ConnectionString";

    [PostgreSqlFact]
    public async Task RequiredSearchFilterPaginationIndexes_ExistAtRuntime()
    {
        await using var dbContext = CreateDbContext();
        var requiredIndexes = new[]
        {
            "ix_products_search_trgm",
            "ix_products_active_name_id",
            "ix_products_active_category_name_id",
            "ix_customers_search_trgm",
            "ix_customers_active_name_id",
            "ix_sales_orders_ordered_at_utc_id",
            "ix_sales_orders_status_ordered_at_utc_id",
            "ix_purchase_orders_ordered_at_utc_id",
            "ix_purchase_orders_status_ordered_at_utc_id"
        };

        await using var command = dbContext.Database.GetDbConnection().CreateCommand();
        command.CommandText =
            """
            SELECT indexname
            FROM pg_indexes
            WHERE schemaname = current_schema()
              AND indexname = ANY (@required_indexes);
            """;
        command.Parameters.Add(new NpgsqlParameter<string[]>("required_indexes", requiredIndexes));

        await dbContext.Database.OpenConnectionAsync();
        var actualIndexes = new HashSet<string>(StringComparer.Ordinal);
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            actualIndexes.Add(reader.GetString(0));
        }

        Assert.Equal(requiredIndexes.Order(), actualIndexes.Order());
    }

    [PostgreSqlFact]
    public async Task ProductAndCustomerSearch_IsCaseInsensitiveAndTreatsWildcardsLiterally()
    {
        var suffix = Guid.NewGuid().ToString("N");
        var categoryId = Guid.NewGuid();
        var unitId = Guid.NewGuid();
        var productId = Guid.NewGuid();
        var customerId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;

        await using var dbContext = CreateDbContext();
        dbContext.Categories.Add(new Category
        {
            Id = categoryId,
            Name = $"Search Category {suffix}",
            IsActive = true
        });
        dbContext.Units.Add(new Unit
        {
            Id = unitId,
            Name = $"Search Unit {suffix}",
            Symbol = "ea",
            IsActive = true
        });
        dbContext.Products.Add(new Product
        {
            Id = productId,
            Name = $"Pro%duct {suffix}",
            Sku = $"SKU_{suffix}",
            CostPrice = 10m,
            SellingPrice = 12m,
            IsActive = true,
            CreatedAtUtc = now,
            UpdatedAtUtc = now,
            CategoryId = categoryId,
            UnitId = unitId
        });
        dbContext.Customers.Add(new Customer
        {
            Id = customerId,
            Name = $"Cus_tomer {suffix}",
            Email = $"SEARCH%{suffix}@example.com".ToLowerInvariant(),
            Phone = $"09{suffix[..8]}",
            IsActive = true,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        });
        await dbContext.SaveChangesAsync();

        try
        {
            var productService = new ProductService(
                dbContext,
                Microsoft.Extensions.Logging.Abstractions.NullLogger<ProductService>.Instance);
            var customerService = new CustomerService(
                dbContext,
                Microsoft.Extensions.Logging.Abstractions.NullLogger<CustomerService>.Instance);

            var products = await productService.GetAllAsync(new ProductListQuery(
                Search: $"PRO%DUCT {suffix.ToUpperInvariant()}",
                Page: 1,
                Limit: 20));
            var customers = await customerService.GetAllAsync(new CustomerListQuery(
                Search: $"CUS_TOMER {suffix.ToUpperInvariant()}",
                Page: 1,
                Limit: 20));

            Assert.Contains(products.Items, product => product.Id == productId);
            Assert.Contains(customers.Items, customer => customer.Id == customerId);
        }
        finally
        {
            await dbContext.Products
                .Where(product => product.Id == productId)
                .ExecuteDeleteAsync();
            await dbContext.Customers
                .Where(customer => customer.Id == customerId)
                .ExecuteDeleteAsync();
            await dbContext.Categories
                .Where(category => category.Id == categoryId)
                .ExecuteDeleteAsync();
            await dbContext.Units
                .Where(unit => unit.Id == unitId)
                .ExecuteDeleteAsync();
        }
    }

    [PostgreSqlFact]
    public async Task SalesAndPurchaseOrderFilters_ReturnInclusiveStablePages()
    {
        var suffix = Guid.NewGuid().ToString("N");
        var customerId = Guid.NewGuid();
        var supplierId = Guid.NewGuid();
        var salesOrderId = Guid.NewGuid();
        var purchaseOrderId = Guid.NewGuid();
        var boundary = DateTimeOffset.UtcNow.AddMinutes(-1);
        var now = DateTimeOffset.UtcNow;

        await using var dbContext = CreateDbContext();
        dbContext.Customers.Add(new Customer
        {
            Id = customerId,
            Name = $"Filter Customer {suffix}",
            IsActive = true,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        });
        dbContext.Suppliers.Add(new Supplier
        {
            Id = supplierId,
            Name = $"Filter Supplier {suffix}",
            IsActive = true,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        });
        dbContext.SalesOrders.Add(new SalesOrder
        {
            Id = salesOrderId,
            OrderNumber = $"SO-PAGE-{suffix}",
            CustomerId = customerId,
            Status = SalesOrderStatus.Confirmed,
            PaymentStatus = PaymentStatus.Unpaid,
            TotalAmount = 0m,
            OrderedAtUtc = boundary,
            ConfirmedAtUtc = boundary,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        });
        dbContext.PurchaseOrders.Add(new PurchaseOrder
        {
            Id = purchaseOrderId,
            OrderNumber = $"PO-PAGE-{suffix}",
            SupplierId = supplierId,
            Status = PurchaseOrderStatus.Confirmed,
            TotalAmount = 0m,
            OrderedAtUtc = boundary,
            ConfirmedAtUtc = boundary,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        });
        await dbContext.SaveChangesAsync();

        try
        {
            var salesService = new SalesOrderService(
                dbContext,
                Microsoft.Extensions.Logging.Abstractions.NullLogger<SalesOrderService>.Instance);
            var purchaseService = new PurchaseOrderService(
                dbContext,
                Microsoft.Extensions.Logging.Abstractions.NullLogger<PurchaseOrderService>.Instance);

            var salesOrders = await salesService.GetAllAsync(new SalesOrderListQuery(
                Status: SalesOrderStatus.Confirmed,
                FromDate: boundary,
                ToDate: boundary,
                Page: 1,
                Limit: 100));
            var purchaseOrders = await purchaseService.GetAllAsync(new PurchaseOrderListQuery(
                Status: PurchaseOrderStatus.Confirmed,
                FromDate: boundary,
                ToDate: boundary,
                Page: 1,
                Limit: 100));

            Assert.Contains(salesOrders.Items, order => order.Id == salesOrderId);
            Assert.Contains(purchaseOrders.Items, order => order.Id == purchaseOrderId);
        }
        finally
        {
            await dbContext.SalesOrders
                .Where(order => order.Id == salesOrderId)
                .ExecuteDeleteAsync();
            await dbContext.PurchaseOrders
                .Where(order => order.Id == purchaseOrderId)
                .ExecuteDeleteAsync();
            await dbContext.Customers
                .Where(customer => customer.Id == customerId)
                .ExecuteDeleteAsync();
            await dbContext.Suppliers
                .Where(supplier => supplier.Id == supplierId)
                .ExecuteDeleteAsync();
        }
    }

    private static AppDbContext CreateDbContext()
    {
        var connectionString = Environment.GetEnvironmentVariable(
            ConnectionStringEnvironmentVariable)
            ?? throw new InvalidOperationException(
                $"Environment variable '{ConnectionStringEnvironmentVariable}' is not configured.");
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(connectionString)
            .Options;

        return new AppDbContext(options);
    }

    private sealed class PostgreSqlFactAttribute : FactAttribute
    {
        public PostgreSqlFactAttribute()
        {
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(
                    ConnectionStringEnvironmentVariable)))
            {
                Skip = $"Set '{ConnectionStringEnvironmentVariable}' to run PostgreSQL integration tests.";
            }
        }
    }
}
