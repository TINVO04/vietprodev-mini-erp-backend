using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using VietProDev.MiniERP.Api.Common.Exceptions;
using VietProDev.MiniERP.Api.Data;
using VietProDev.MiniERP.Api.Data.Entities;
using VietProDev.MiniERP.Api.Features.Categories;
using VietProDev.MiniERP.Api.Features.Categories.Dtos;

namespace VietProDev.MiniERP.Api.Tests;

public sealed class CategoryServiceTests
{
    [Fact]
    public async Task CreateAsync_ValidRequest_CreatesCategory()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var service = CreateService(dbContext);

        var result = await service.CreateAsync(
            new CreateCategoryRequest("  Electronics  ", "  Electronic products  "));

        Assert.Equal("Electronics", result.Name);
        Assert.Equal("Electronic products", result.Description);
        Assert.True(result.IsActive);
        Assert.Equal(1, await dbContext.Categories.CountAsync());
    }

    [Fact]
    public async Task CreateAsync_DuplicateName_ThrowsConflictException()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var service = CreateService(dbContext);

        await service.CreateAsync(new CreateCategoryRequest("Electronics", null));

        var exception = await Assert.ThrowsAsync<ConflictException>(() =>
            service.CreateAsync(new CreateCategoryRequest("Electronics", null)));

        Assert.Equal("Category name already exists.", exception.Message);
    }

    [Fact]
    public async Task UpdateAsync_DuplicateName_ThrowsConflictException()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var service = CreateService(dbContext);
        var first = await service.CreateAsync(new CreateCategoryRequest("Electronics", null));
        var second = await service.CreateAsync(new CreateCategoryRequest("Furniture", null));

        var exception = await Assert.ThrowsAsync<ConflictException>(() =>
            service.UpdateAsync(
                second.Id,
                new UpdateCategoryRequest(first.Name, null)));

        Assert.Equal("Category name already exists.", exception.Message);
    }

    [Fact]
    public async Task GetByIdAsync_MissingCategory_ThrowsNotFoundException()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var service = CreateService(dbContext);

        await Assert.ThrowsAsync<NotFoundException>(() =>
            service.GetByIdAsync(Guid.NewGuid()));
    }

    [Fact]
    public async Task DeleteAsync_CategoryReferencedByProduct_ThrowsConflictAndKeepsCategoryActive()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var service = CreateService(dbContext);
        var category = await service.CreateAsync(
            new CreateCategoryRequest("Electronics", null));
        var unit = new Unit
        {
            Id = Guid.NewGuid(),
            Name = "Piece",
            Symbol = "pcs",
            IsActive = true
        };
        var now = DateTimeOffset.UtcNow;

        dbContext.Units.Add(unit);
        dbContext.Products.Add(new Product
        {
            Id = Guid.NewGuid(),
            Name = "Laptop",
            Sku = "LAPTOP-001",
            CostPrice = 1000,
            SellingPrice = 1200,
            IsActive = true,
            CreatedAtUtc = now,
            UpdatedAtUtc = now,
            CategoryId = category.Id,
            UnitId = unit.Id
        });
        await dbContext.SaveChangesAsync();

        await Assert.ThrowsAsync<ConflictException>(() =>
            service.DeleteAsync(category.Id));

        Assert.True((await dbContext.Categories.SingleAsync()).IsActive);
    }

    [Fact]
    public async Task DeleteAsync_UnreferencedCategory_SoftDeletesAndHidesCategory()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var service = CreateService(dbContext);
        var category = await service.CreateAsync(
            new CreateCategoryRequest("Electronics", null));

        await service.DeleteAsync(category.Id);

        var persistedCategory = await dbContext.Categories
            .SingleAsync(item => item.Id == category.Id);
        Assert.False(persistedCategory.IsActive);
        await Assert.ThrowsAsync<NotFoundException>(() =>
            service.GetByIdAsync(category.Id));
        Assert.DoesNotContain(
            await service.GetAllAsync(),
            item => item.Id == category.Id);
    }

    [Fact]
    public async Task CreateAsync_NameOwnedBySoftDeletedCategory_ThrowsConflictException()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var service = CreateService(dbContext);
        var category = await service.CreateAsync(
            new CreateCategoryRequest("Electronics", null));
        await service.DeleteAsync(category.Id);

        var exception = await Assert.ThrowsAsync<ConflictException>(() =>
            service.CreateAsync(new CreateCategoryRequest("Electronics", null)));

        Assert.Equal("Category name already exists.", exception.Message);
    }

    [Fact]
    public async Task UpdateAsync_SoftDeletedCategory_ThrowsNotFoundException()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var service = CreateService(dbContext);
        var category = await service.CreateAsync(
            new CreateCategoryRequest("Electronics", null));
        await service.DeleteAsync(category.Id);

        await Assert.ThrowsAsync<NotFoundException>(() =>
            service.UpdateAsync(
                category.Id,
                new UpdateCategoryRequest("Updated category", null)));
    }

    private static CategoryService CreateService(AppDbContext dbContext) =>
        new(dbContext, NullLogger<CategoryService>.Instance);
}
