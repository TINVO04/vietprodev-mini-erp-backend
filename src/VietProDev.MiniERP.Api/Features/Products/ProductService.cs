using Microsoft.EntityFrameworkCore;
using VietProDev.MiniERP.Api.Common.Pagination;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using VietProDev.MiniERP.Api.Common.Exceptions;
using VietProDev.MiniERP.Api.Data;
using VietProDev.MiniERP.Api.Data.Entities;
using VietProDev.MiniERP.Api.Features.Products.Dtos;

namespace VietProDev.MiniERP.Api.Features.Products;

public sealed class ProductService(
    AppDbContext dbContext,
    ILogger<ProductService> logger) : IProductService
{
    public async Task<ProductResponse> CreateAsync(
        CreateProductRequest request,
        CancellationToken cancellationToken = default)
    {
        await using var transaction = await BeginTransactionIfRelationalAsync(cancellationToken);

        var sku = request.Sku.Trim();
        await EnsureSkuIsUniqueAsync(sku, null, cancellationToken);

        var category = await GetActiveCategoryAsync(request.CategoryId, cancellationToken);
        var unit = await GetActiveUnitAsync(request.UnitId, cancellationToken);
        var now = DateTimeOffset.UtcNow;
        var product = new Product
        {
            Id = Guid.NewGuid(),
            Name = request.Name.Trim(),
            Sku = sku,
            Description = NormalizeOptional(request.Description),
            CostPrice = request.CostPrice,
            SellingPrice = request.SellingPrice,
            IsActive = true,
            CreatedAtUtc = now,
            UpdatedAtUtc = now,
            CategoryId = category.Id,
            UnitId = unit.Id
        };

        dbContext.Products.Add(product);
        await SaveChangesHandlingSkuConflictAsync(cancellationToken);

        if (transaction is not null)
        {
            await transaction.CommitAsync(cancellationToken);
        }

        logger.LogInformation("Product {ProductId} was created.", product.Id);

        return MapToResponse(product, category, unit);
    }

    public async Task<PaginatedResponse<ProductResponse>> GetAllAsync(
        ProductListQuery query,
        CancellationToken cancellationToken = default)
    {
        var products = dbContext.Products
            .AsNoTracking()
            .Where(product => product.IsActive);

        var search = NormalizeOptional(query.Search);
        if (search is not null)
        {
            if (dbContext.Database.IsNpgsql())
            {
                var pattern = $"%{EscapeLikePattern(search)}%";
                products = products.Where(product =>
                    EF.Functions.ILike(product.Name, pattern, "\\") ||
                    EF.Functions.ILike(product.Sku, pattern, "\\"));
            }
            else
            {
                var normalizedSearch = search.ToLowerInvariant();
                products = products.Where(product =>
                    product.Name.ToLower().Contains(normalizedSearch) ||
                    product.Sku.ToLower().Contains(normalizedSearch));
            }
        }

        if (query.CategoryId.HasValue)
        {
            products = products.Where(product => product.CategoryId == query.CategoryId.Value);
        }

        var totalItems = await products.CountAsync(cancellationToken);
        var items = await products
            .OrderBy(product => product.Name)
            .ThenBy(product => product.Id)
            .Skip((query.Page - 1) * query.Limit)
            .Take(query.Limit)
            .Select(product => new ProductResponse(
                product.Id,
                product.Name,
                product.Sku,
                product.Description,
                product.CostPrice,
                product.SellingPrice,
                product.IsActive,
                product.CreatedAtUtc,
                product.UpdatedAtUtc,
                product.CategoryId,
                product.Category.Name,
                product.UnitId,
                product.Unit.Name,
                product.Unit.Symbol))
            .ToListAsync(cancellationToken);

        return PaginatedResponse<ProductResponse>.Create(
            items,
            query.Page,
            query.Limit,
            totalItems);
    }

    public async Task<ProductResponse> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var product = await dbContext.Products
            .AsNoTracking()
            .Where(product => product.Id == id && product.IsActive)
            .Select(product => new ProductResponse(
                product.Id,
                product.Name,
                product.Sku,
                product.Description,
                product.CostPrice,
                product.SellingPrice,
                product.IsActive,
                product.CreatedAtUtc,
                product.UpdatedAtUtc,
                product.CategoryId,
                product.Category.Name,
                product.UnitId,
                product.Unit.Name,
                product.Unit.Symbol))
            .SingleOrDefaultAsync(cancellationToken);

        return product ?? throw new NotFoundException($"Product '{id}' was not found.");
    }

    public async Task<ProductResponse> UpdateAsync(
        Guid id,
        UpdateProductRequest request,
        CancellationToken cancellationToken = default)
    {
        await using var transaction = await BeginTransactionIfRelationalAsync(cancellationToken);
        await LockProductAsync(id, cancellationToken);

        var product = await dbContext.Products
            .SingleOrDefaultAsync(
                product => product.Id == id && product.IsActive,
                cancellationToken)
            ?? throw new NotFoundException($"Product '{id}' was not found.");

        var sku = request.Sku.Trim();
        await EnsureSkuIsUniqueAsync(sku, id, cancellationToken);

        var category = await GetActiveCategoryAsync(request.CategoryId, cancellationToken);
        var unit = await GetActiveUnitAsync(request.UnitId, cancellationToken);

        product.Name = request.Name.Trim();
        product.Sku = sku;
        product.Description = NormalizeOptional(request.Description);
        product.CostPrice = request.CostPrice;
        product.SellingPrice = request.SellingPrice;
        product.CategoryId = category.Id;
        product.UnitId = unit.Id;
        product.UpdatedAtUtc = DateTimeOffset.UtcNow;

        await SaveChangesHandlingSkuConflictAsync(cancellationToken);

        if (transaction is not null)
        {
            await transaction.CommitAsync(cancellationToken);
        }

        logger.LogInformation("Product {ProductId} was updated.", product.Id);

        return MapToResponse(product, category, unit);
    }

    public async Task DeleteAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        await using var transaction = await BeginTransactionIfRelationalAsync(cancellationToken);
        await LockProductAsync(id, cancellationToken);

        var product = await dbContext.Products
            .SingleOrDefaultAsync(
                product => product.Id == id && product.IsActive,
                cancellationToken)
            ?? throw new NotFoundException($"Product '{id}' was not found.");

        product.IsActive = false;
        product.UpdatedAtUtc = DateTimeOffset.UtcNow;

        await dbContext.SaveChangesAsync(cancellationToken);

        if (transaction is not null)
        {
            await transaction.CommitAsync(cancellationToken);
        }

        logger.LogInformation("Product {ProductId} was deactivated.", product.Id);
    }

    private async Task EnsureSkuIsUniqueAsync(
        string sku,
        Guid? excludedProductId,
        CancellationToken cancellationToken)
    {
        var skuExists = await dbContext.Products
            .AsNoTracking()
            .AnyAsync(
                product => product.Sku == sku
                    && (!excludedProductId.HasValue || product.Id != excludedProductId.Value),
                cancellationToken);

        if (skuExists)
        {
            logger.LogWarning("A product SKU conflict was detected.");
            throw CreateSkuConflictException();
        }
    }

    private async Task<Category> GetActiveCategoryAsync(
        Guid categoryId,
        CancellationToken cancellationToken)
    {
        await LockCategoryAsync(categoryId, cancellationToken);

        return await dbContext.Categories
            .AsNoTracking()
            .SingleOrDefaultAsync(
                category => category.Id == categoryId && category.IsActive,
                cancellationToken)
            ?? throw new NotFoundException($"Category '{categoryId}' was not found.");
    }

    private async Task<Unit> GetActiveUnitAsync(
        Guid unitId,
        CancellationToken cancellationToken)
    {
        await LockUnitAsync(unitId, cancellationToken);

        return await dbContext.Units
            .AsNoTracking()
            .SingleOrDefaultAsync(
                unit => unit.Id == unitId && unit.IsActive,
                cancellationToken)
            ?? throw new NotFoundException($"Unit '{unitId}' was not found.");
    }

    private async Task<IDbContextTransaction?> BeginTransactionIfRelationalAsync(
        CancellationToken cancellationToken)
    {
        return dbContext.Database.IsRelational()
            ? await dbContext.Database.BeginTransactionAsync(cancellationToken)
            : null;
    }

    private async Task LockCategoryAsync(
        Guid categoryId,
        CancellationToken cancellationToken)
    {
        if (!dbContext.Database.IsRelational())
        {
            return;
        }

        await dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT id FROM categories WHERE id = {categoryId} FOR UPDATE",
            cancellationToken);
    }

    private async Task LockUnitAsync(
        Guid unitId,
        CancellationToken cancellationToken)
    {
        if (!dbContext.Database.IsRelational())
        {
            return;
        }

        await dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT id FROM units WHERE id = {unitId} FOR UPDATE",
            cancellationToken);
    }

    private async Task LockProductAsync(
        Guid productId,
        CancellationToken cancellationToken)
    {
        if (!dbContext.Database.IsRelational())
        {
            return;
        }

        await dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT id FROM products WHERE id = {productId} FOR UPDATE",
            cancellationToken);
    }

    private async Task SaveChangesHandlingSkuConflictAsync(
        CancellationToken cancellationToken)
    {
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception)
            when (exception.InnerException is PostgresException
            {
                SqlState: PostgresErrorCodes.UniqueViolation,
                ConstraintName: "ux_products_sku"
            })
        {
            logger.LogWarning(
                exception,
                "The product SKU unique constraint {ConstraintName} was violated.",
                "ux_products_sku");

            throw CreateSkuConflictException();
        }
    }

    private static string EscapeLikePattern(string value) =>
        value
            .Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("%", "\\%", StringComparison.Ordinal)
            .Replace("_", "\\_", StringComparison.Ordinal);

    private static ConflictException CreateSkuConflictException() =>
        new(
            "Product SKU already exists.",
            new Dictionary<string, string[]>
            {
                [nameof(CreateProductRequest.Sku)] = ["Product SKU must be unique."]
            });

    private static ProductResponse MapToResponse(
        Product product,
        Category category,
        Unit unit) =>
        new(
            product.Id,
            product.Name,
            product.Sku,
            product.Description,
            product.CostPrice,
            product.SellingPrice,
            product.IsActive,
            product.CreatedAtUtc,
            product.UpdatedAtUtc,
            category.Id,
            category.Name,
            unit.Id,
            unit.Name,
            unit.Symbol);

    private static string? NormalizeOptional(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
