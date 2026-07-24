using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using VietProDev.MiniERP.Api.Common.Exceptions;
using VietProDev.MiniERP.Api.Data;
using VietProDev.MiniERP.Api.Data.Entities;
using VietProDev.MiniERP.Api.Features.Units;
using VietProDev.MiniERP.Api.Features.Units.Dtos;

namespace VietProDev.MiniERP.Api.Tests;

public sealed class UnitServiceTests
{
    [Fact]
    public async Task CreateAsync_ValidRequest_CreatesUnit()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var service = CreateService(dbContext);

        var result = await service.CreateAsync(
            new CreateUnitRequest("  Piece  ", "  pcs  "));

        Assert.Equal("Piece", result.Name);
        Assert.Equal("pcs", result.Symbol);
        Assert.True(result.IsActive);
        Assert.Equal(1, await dbContext.Units.CountAsync());
    }

    [Fact]
    public async Task CreateAsync_DuplicateName_ThrowsConflictException()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var service = CreateService(dbContext);

        await service.CreateAsync(new CreateUnitRequest("Piece", null));

        var exception = await Assert.ThrowsAsync<ConflictException>(() =>
            service.CreateAsync(new CreateUnitRequest("Piece", null)));

        Assert.Equal("Unit name already exists.", exception.Message);
    }

    [Fact]
    public async Task UpdateAsync_DuplicateName_ThrowsConflictException()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var service = CreateService(dbContext);
        var first = await service.CreateAsync(new CreateUnitRequest("Piece", "pcs"));
        var second = await service.CreateAsync(new CreateUnitRequest("Box", "box"));

        var exception = await Assert.ThrowsAsync<ConflictException>(() =>
            service.UpdateAsync(
                second.Id,
                new UpdateUnitRequest(first.Name, second.Symbol)));

        Assert.Equal("Unit name already exists.", exception.Message);
    }

    [Fact]
    public async Task GetByIdAsync_MissingUnit_ThrowsNotFoundException()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var service = CreateService(dbContext);

        await Assert.ThrowsAsync<NotFoundException>(() =>
            service.GetByIdAsync(Guid.NewGuid()));
    }

    [Fact]
    public async Task DeleteAsync_UnitReferencedByProduct_ThrowsConflictAndKeepsUnitActive()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var service = CreateService(dbContext);
        var unit = await service.CreateAsync(new CreateUnitRequest("Piece", "pcs"));
        var category = new Category
        {
            Id = Guid.NewGuid(),
            Name = "Electronics",
            IsActive = true
        };
        var now = DateTimeOffset.UtcNow;

        dbContext.Categories.Add(category);
        dbContext.Products.Add(new Product
        {
            Id = Guid.NewGuid(),
            Name = "Laptop",
            Sku = "LAPTOP-UNIT-001",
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
            service.DeleteAsync(unit.Id));

        Assert.True((await dbContext.Units.SingleAsync()).IsActive);
    }

    [Fact]
    public async Task DeleteAsync_UnreferencedUnit_SoftDeletesAndHidesUnit()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var service = CreateService(dbContext);
        var unit = await service.CreateAsync(new CreateUnitRequest("Piece", "pcs"));

        await service.DeleteAsync(unit.Id);

        var persistedUnit = await dbContext.Units.SingleAsync(item => item.Id == unit.Id);
        Assert.False(persistedUnit.IsActive);
        await Assert.ThrowsAsync<NotFoundException>(() => service.GetByIdAsync(unit.Id));
        Assert.DoesNotContain(await service.GetAllAsync(), item => item.Id == unit.Id);
    }

    [Fact]
    public async Task CreateAsync_NameOwnedBySoftDeletedUnit_ThrowsConflictException()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var service = CreateService(dbContext);
        var unit = await service.CreateAsync(new CreateUnitRequest("Piece", "pcs"));
        await service.DeleteAsync(unit.Id);

        var exception = await Assert.ThrowsAsync<ConflictException>(() =>
            service.CreateAsync(new CreateUnitRequest("Piece", null)));

        Assert.Equal("Unit name already exists.", exception.Message);
    }

    [Fact]
    public async Task UpdateAsync_SoftDeletedUnit_ThrowsNotFoundException()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var service = CreateService(dbContext);
        var unit = await service.CreateAsync(new CreateUnitRequest("Piece", "pcs"));
        await service.DeleteAsync(unit.Id);

        await Assert.ThrowsAsync<NotFoundException>(() =>
            service.UpdateAsync(unit.Id, new UpdateUnitRequest("Updated unit", "u")));
    }

    private static UnitService CreateService(AppDbContext dbContext) =>
        new(dbContext, NullLogger<UnitService>.Instance);
}
