using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using VietProDev.MiniERP.Api.Common.Exceptions;
using VietProDev.MiniERP.Api.Data;
using VietProDev.MiniERP.Api.Data.Entities;
using VietProDev.MiniERP.Api.Features.Categories.Dtos;

namespace VietProDev.MiniERP.Api.Features.Categories;

public sealed class CategoryService(
    AppDbContext dbContext,
    ILogger<CategoryService> logger) : ICategoryService
{
    public async Task<CategoryResponse> CreateAsync(
        CreateCategoryRequest request,
        CancellationToken cancellationToken = default)
    {
        var name = request.Name.Trim();
        await EnsureNameIsUniqueAsync(name, null, cancellationToken);

        var category = new Category
        {
            Id = Guid.NewGuid(),
            Name = name,
            Description = NormalizeOptional(request.Description),
            IsActive = true
        };

        dbContext.Categories.Add(category);
        await SaveChangesHandlingNameConflictAsync(cancellationToken);

        logger.LogInformation("Category {CategoryId} was created.", category.Id);

        return MapToResponse(category);
    }

    public async Task<IReadOnlyList<CategoryResponse>> GetAllAsync(
        CancellationToken cancellationToken = default)
    {
        return await dbContext.Categories
            .AsNoTracking()
            .Where(category => category.IsActive)
            .OrderBy(category => category.Name)
            .ThenBy(category => category.Id)
            .Select(category => new CategoryResponse(
                category.Id,
                category.Name,
                category.Description,
                category.IsActive))
            .ToListAsync(cancellationToken);
    }

    public async Task<CategoryResponse> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var category = await dbContext.Categories
            .AsNoTracking()
            .Where(category => category.Id == id && category.IsActive)
            .Select(category => new CategoryResponse(
                category.Id,
                category.Name,
                category.Description,
                category.IsActive))
            .SingleOrDefaultAsync(cancellationToken);

        return category ?? throw new NotFoundException($"Category '{id}' was not found.");
    }

    public async Task<CategoryResponse> UpdateAsync(
        Guid id,
        UpdateCategoryRequest request,
        CancellationToken cancellationToken = default)
    {
        var category = await dbContext.Categories
            .SingleOrDefaultAsync(
                category => category.Id == id && category.IsActive,
                cancellationToken)
            ?? throw new NotFoundException($"Category '{id}' was not found.");

        var name = request.Name.Trim();
        await EnsureNameIsUniqueAsync(name, id, cancellationToken);

        category.Name = name;
        category.Description = NormalizeOptional(request.Description);

        await SaveChangesHandlingNameConflictAsync(cancellationToken);

        logger.LogInformation("Category {CategoryId} was updated.", category.Id);

        return MapToResponse(category);
    }

    public async Task DeleteAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        await using var transaction = await BeginTransactionIfRelationalAsync(cancellationToken);
        await LockCategoryAsync(id, cancellationToken);

        var category = await dbContext.Categories
            .SingleOrDefaultAsync(
                category => category.Id == id && category.IsActive,
                cancellationToken)
            ?? throw new NotFoundException($"Category '{id}' was not found.");

        var isUsedByProduct = await dbContext.Products
            .AsNoTracking()
            .AnyAsync(product => product.CategoryId == id, cancellationToken);

        if (isUsedByProduct)
        {
            logger.LogWarning(
                "Deactivation was rejected for category {CategoryId} because products reference it.",
                category.Id);

            throw new ConflictException(
                "Category cannot be deactivated because products reference it.");
        }

        category.IsActive = false;
        await dbContext.SaveChangesAsync(cancellationToken);

        if (transaction is not null)
        {
            await transaction.CommitAsync(cancellationToken);
        }

        logger.LogInformation("Category {CategoryId} was deactivated.", category.Id);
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

    private async Task EnsureNameIsUniqueAsync(
        string name,
        Guid? excludedCategoryId,
        CancellationToken cancellationToken)
    {
        var nameExists = await dbContext.Categories
            .AsNoTracking()
            .AnyAsync(
                category => category.Name == name
                    && (!excludedCategoryId.HasValue || category.Id != excludedCategoryId.Value),
                cancellationToken);

        if (nameExists)
        {
            logger.LogWarning("A category name conflict was detected.");
            throw CreateNameConflictException();
        }
    }

    private async Task SaveChangesHandlingNameConflictAsync(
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
                ConstraintName: "ux_categories_name"
            })
        {
            logger.LogWarning(
                exception,
                "The category name unique constraint {ConstraintName} was violated.",
                "ux_categories_name");

            throw CreateNameConflictException();
        }
    }

    private static ConflictException CreateNameConflictException() =>
        new(
            "Category name already exists.",
            new Dictionary<string, string[]>
            {
                [nameof(CreateCategoryRequest.Name)] = ["Category name must be unique."]
            });

    private static CategoryResponse MapToResponse(Category category) =>
        new(
            category.Id,
            category.Name,
            category.Description,
            category.IsActive);

    private static string? NormalizeOptional(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
