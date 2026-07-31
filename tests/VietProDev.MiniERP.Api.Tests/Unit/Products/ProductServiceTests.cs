using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using VietProDev.MiniERP.Api.Common.Exceptions;
using VietProDev.MiniERP.Api.Data;
using VietProDev.MiniERP.Api.Data.Entities;
using VietProDev.MiniERP.Api.Features.Products;
using VietProDev.MiniERP.Api.Features.Products.Dtos;

namespace VietProDev.MiniERP.Api.Tests;

public sealed class ProductServiceTests
{
    [Fact]
    public async Task CreateAsync_ValidRequest_CreatesProductWithCategoryAndUnit()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var (category, unit) = await SeedReferencesAsync(dbContext);
        var service = CreateService(dbContext);

        var result = await service.CreateAsync(CreateRequest(category.Id, unit.Id));

        Assert.Equal("Laptop", result.Name);
        Assert.Equal("LAPTOP-001", result.Sku);
        Assert.Equal(category.Name, result.CategoryName);
        Assert.Equal(unit.Name, result.UnitName);
        Assert.Equal(unit.Symbol, result.UnitSymbol);
        Assert.True(result.IsActive);
        Assert.Equal(1, await dbContext.Products.CountAsync());
    }

    [Fact]
    public async Task CreateAsync_DuplicateSku_ThrowsConflictException()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var (category, unit) = await SeedReferencesAsync(dbContext);
        var service = CreateService(dbContext);

        await service.CreateAsync(CreateRequest(category.Id, unit.Id));

        var exception = await Assert.ThrowsAsync<ConflictException>(() =>
            service.CreateAsync(CreateRequest(category.Id, unit.Id, "LAPTOP-001")));

        Assert.Equal("Product SKU already exists.", exception.Message);
    }

    [Fact]
    public async Task UpdateAsync_DuplicateSku_ThrowsConflictException()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var (category, unit) = await SeedReferencesAsync(dbContext);
        var service = CreateService(dbContext);
        var first = await service.CreateAsync(
            CreateRequest(category.Id, unit.Id, "LAPTOP-001"));
        var second = await service.CreateAsync(
            CreateRequest(category.Id, unit.Id, "LAPTOP-002"));

        var exception = await Assert.ThrowsAsync<ConflictException>(() =>
            service.UpdateAsync(
                second.Id,
                CreateUpdateRequest(category.Id, unit.Id, first.Sku)));

        Assert.Equal("Product SKU already exists.", exception.Message);
    }

    [Fact]
    public async Task CreateAsync_MissingCategory_ThrowsNotFoundException()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var (_, unit) = await SeedReferencesAsync(dbContext);
        var service = CreateService(dbContext);

        var exception = await Assert.ThrowsAsync<NotFoundException>(() =>
            service.CreateAsync(CreateRequest(Guid.NewGuid(), unit.Id)));

        Assert.StartsWith("Category", exception.Message);
    }

    [Fact]
    public async Task CreateAsync_InactiveCategory_ThrowsNotFoundException()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var (category, unit) = await SeedReferencesAsync(dbContext);
        category.IsActive = false;
        await dbContext.SaveChangesAsync();
        var service = CreateService(dbContext);

        await Assert.ThrowsAsync<NotFoundException>(() =>
            service.CreateAsync(CreateRequest(category.Id, unit.Id)));
    }

    [Fact]
    public async Task CreateAsync_InactiveUnit_ThrowsNotFoundException()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var (category, unit) = await SeedReferencesAsync(dbContext);
        unit.IsActive = false;
        await dbContext.SaveChangesAsync();
        var service = CreateService(dbContext);

        await Assert.ThrowsAsync<NotFoundException>(() =>
            service.CreateAsync(CreateRequest(category.Id, unit.Id)));
    }

    [Fact]
    public async Task GetByIdAsync_MissingProduct_ThrowsNotFoundException()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var service = CreateService(dbContext);

        await Assert.ThrowsAsync<NotFoundException>(() =>
            service.GetByIdAsync(Guid.NewGuid()));
    }

    [Fact]
    public async Task DeleteAsync_Product_DeactivatesAndHidesProduct()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var (category, unit) = await SeedReferencesAsync(dbContext);
        var service = CreateService(dbContext);
        var product = await service.CreateAsync(CreateRequest(category.Id, unit.Id));

        await service.DeleteAsync(product.Id);

        var persistedProduct = await dbContext.Products
            .SingleAsync(item => item.Id == product.Id);
        Assert.False(persistedProduct.IsActive);
        Assert.Equal(product.Sku, persistedProduct.Sku);
        await Assert.ThrowsAsync<NotFoundException>(() => service.GetByIdAsync(product.Id));
        var page = await service.GetAllAsync(new ProductListQuery());
        Assert.DoesNotContain(page.Items, item => item.Id == product.Id);
    }

    [Fact]
    public async Task DeleteAsync_ProductWithInventory_DeactivatesProductAndPreservesInventory()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var (category, unit) = await SeedReferencesAsync(dbContext);
        var service = CreateService(dbContext);
        var product = await service.CreateAsync(CreateRequest(category.Id, unit.Id));
        var inventory = new Inventory
        {
            Id = Guid.NewGuid(),
            ProductId = product.Id,
            Quantity = 25,
            UpdatedAtUtc = DateTimeOffset.UtcNow
        };
        dbContext.Inventory.Add(inventory);
        await dbContext.SaveChangesAsync();

        await service.DeleteAsync(product.Id);

        Assert.False((await dbContext.Products.SingleAsync(item => item.Id == product.Id)).IsActive);
        var persistedInventory = await dbContext.Inventory
            .SingleAsync(item => item.ProductId == product.Id);
        Assert.Equal(inventory.Id, persistedInventory.Id);
        Assert.Equal(25, persistedInventory.Quantity);
    }

    [Fact]
    public async Task CreateAsync_SkuOwnedByDeactivatedProduct_ThrowsConflictException()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var (category, unit) = await SeedReferencesAsync(dbContext);
        var service = CreateService(dbContext);
        var product = await service.CreateAsync(CreateRequest(category.Id, unit.Id));
        await service.DeleteAsync(product.Id);

        var exception = await Assert.ThrowsAsync<ConflictException>(() =>
            service.CreateAsync(CreateRequest(category.Id, unit.Id, product.Sku)));

        Assert.Equal("Product SKU already exists.", exception.Message);
    }

    [Fact]
    public async Task UpdateAsync_DeactivatedProduct_ThrowsNotFoundException()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var (category, unit) = await SeedReferencesAsync(dbContext);
        var service = CreateService(dbContext);
        var product = await service.CreateAsync(CreateRequest(category.Id, unit.Id));
        await service.DeleteAsync(product.Id);

        await Assert.ThrowsAsync<NotFoundException>(() =>
            service.UpdateAsync(
                product.Id,
                CreateUpdateRequest(category.Id, unit.Id, product.Sku)));
    }

    [Fact]
    public async Task GetAllAsync_SearchMatchesNameOrSkuCaseInsensitivelyAndExcludesInactiveProducts()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var (category, unit) = await SeedReferencesAsync(dbContext);
        var service = CreateService(dbContext);
        var nameMatch = await service.CreateAsync(
            CreateRequest(category.Id, unit.Id, "MON-001", "Office Monitor"));
        var skuMatch = await service.CreateAsync(
            CreateRequest(category.Id, unit.Id, "SPECIAL-KEYBOARD", "Keyboard"));
        var inactiveMatch = await service.CreateAsync(
            CreateRequest(category.Id, unit.Id, "MON-002", "Portable Monitor"));
        await service.DeleteAsync(inactiveMatch.Id);

        var nameResults = await service.GetAllAsync(new ProductListQuery("  MONITOR  "));
        var skuResults = await service.GetAllAsync(new ProductListQuery("special-key"));

        Assert.Equal([nameMatch.Id], nameResults.Items.Select(item => item.Id));
        Assert.Equal([skuMatch.Id], skuResults.Items.Select(item => item.Id));
        Assert.Equal(1, nameResults.TotalItems);
        Assert.Equal(1, skuResults.TotalItems);
    }

    [Fact]
    public async Task GetAllAsync_CategoryFilterIsAppliedBeforePagination()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var (category, unit) = await SeedReferencesAsync(dbContext);
        var otherCategory = new Category
        {
            Id = Guid.NewGuid(),
            Name = "Furniture",
            IsActive = true
        };
        dbContext.Categories.Add(otherCategory);
        await dbContext.SaveChangesAsync();
        var service = CreateService(dbContext);
        var expected = await service.CreateAsync(
            CreateRequest(otherCategory.Id, unit.Id, "CHAIR-001", "Office Chair"));
        await service.CreateAsync(
            CreateRequest(category.Id, unit.Id, "MON-001", "Office Monitor"));

        var result = await service.GetAllAsync(
            new ProductListQuery(CategoryId: otherCategory.Id, Page: 1, Limit: 1));

        Assert.Equal([expected.Id], result.Items.Select(item => item.Id));
        Assert.Equal(1, result.TotalItems);
        Assert.Equal(1, result.TotalPages);
        Assert.False(result.HasPreviousPage);
        Assert.False(result.HasNextPage);
    }

    [Fact]
    public async Task GetAllAsync_PaginatesUsingStableNameOrderingAndReturnsEmptyBeyondLastPage()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var (category, unit) = await SeedReferencesAsync(dbContext);
        var service = CreateService(dbContext);
        await service.CreateAsync(CreateRequest(category.Id, unit.Id, "Z-001", "Zulu"));
        await service.CreateAsync(CreateRequest(category.Id, unit.Id, "A-001", "Alpha"));
        await service.CreateAsync(CreateRequest(category.Id, unit.Id, "B-001", "Beta"));

        var secondPage = await service.GetAllAsync(new ProductListQuery(Page: 2, Limit: 2));
        var beyondLastPage = await service.GetAllAsync(new ProductListQuery(Page: 3, Limit: 2));

        Assert.Equal(["Zulu"], secondPage.Items.Select(item => item.Name));
        Assert.Equal(3, secondPage.TotalItems);
        Assert.Equal(2, secondPage.TotalPages);
        Assert.True(secondPage.HasPreviousPage);
        Assert.False(secondPage.HasNextPage);
        Assert.Empty(beyondLastPage.Items);
        Assert.Equal(3, beyondLastPage.TotalItems);
    }

    private static async Task<(Category Category, Unit Unit)> SeedReferencesAsync(
        AppDbContext dbContext)
    {
        var category = new Category
        {
            Id = Guid.NewGuid(),
            Name = "Electronics",
            IsActive = true
        };
        var unit = new Unit
        {
            Id = Guid.NewGuid(),
            Name = "Piece",
            Symbol = "pcs",
            IsActive = true
        };

        dbContext.Categories.Add(category);
        dbContext.Units.Add(unit);
        await dbContext.SaveChangesAsync();

        return (category, unit);
    }

    private static CreateProductRequest CreateRequest(
        Guid categoryId,
        Guid unitId,
        string sku = "LAPTOP-001",
        string name = "Laptop") =>
        new(
            $"  {name}  ",
            $"  {sku}  ",
            "  Product description  ",
            1000,
            1200,
            categoryId,
            unitId);

    private static UpdateProductRequest CreateUpdateRequest(
        Guid categoryId,
        Guid unitId,
        string sku) =>
        new(
            "Updated Laptop",
            sku,
            "Updated description",
            1100,
            1300,
            categoryId,
            unitId);

    private static ProductService CreateService(AppDbContext dbContext) =>
        new(dbContext, NullLogger<ProductService>.Instance);
}
