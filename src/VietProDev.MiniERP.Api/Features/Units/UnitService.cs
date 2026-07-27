using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using VietProDev.MiniERP.Api.Common.Exceptions;
using VietProDev.MiniERP.Api.Data;
using VietProDev.MiniERP.Api.Data.Entities;
using VietProDev.MiniERP.Api.Features.Units.Dtos;

namespace VietProDev.MiniERP.Api.Features.Units;

public sealed class UnitService(
    AppDbContext dbContext,
    ILogger<UnitService> logger) : IUnitService
{
    public async Task<UnitResponse> CreateAsync(
        CreateUnitRequest request,
        CancellationToken cancellationToken = default)
    {
        var name = request.Name.Trim();
        await EnsureNameIsUniqueAsync(name, null, cancellationToken);

        var unit = new Unit
        {
            Id = Guid.NewGuid(),
            Name = name,
            Symbol = NormalizeOptional(request.Symbol),
            IsActive = true
        };

        dbContext.Units.Add(unit);
        await SaveChangesHandlingNameConflictAsync(cancellationToken);

        logger.LogInformation("Unit {UnitId} was created.", unit.Id);

        return MapToResponse(unit);
    }

    public async Task<IReadOnlyList<UnitResponse>> GetAllAsync(
        CancellationToken cancellationToken = default)
    {
        return await dbContext.Units
            .AsNoTracking()
            .Where(unit => unit.IsActive)
            .OrderBy(unit => unit.Name)
            .ThenBy(unit => unit.Id)
            .Select(unit => new UnitResponse(
                unit.Id,
                unit.Name,
                unit.Symbol,
                unit.IsActive))
            .ToListAsync(cancellationToken);
    }

    public async Task<UnitResponse> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var unit = await dbContext.Units
            .AsNoTracking()
            .Where(unit => unit.Id == id && unit.IsActive)
            .Select(unit => new UnitResponse(
                unit.Id,
                unit.Name,
                unit.Symbol,
                unit.IsActive))
            .SingleOrDefaultAsync(cancellationToken);

        return unit ?? throw new NotFoundException($"Unit '{id}' was not found.");
    }

    public async Task<UnitResponse> UpdateAsync(
        Guid id,
        UpdateUnitRequest request,
        CancellationToken cancellationToken = default)
    {
        var unit = await dbContext.Units
            .SingleOrDefaultAsync(
                unit => unit.Id == id && unit.IsActive,
                cancellationToken)
            ?? throw new NotFoundException($"Unit '{id}' was not found.");

        var name = request.Name.Trim();
        await EnsureNameIsUniqueAsync(name, id, cancellationToken);

        unit.Name = name;
        unit.Symbol = NormalizeOptional(request.Symbol);

        await SaveChangesHandlingNameConflictAsync(cancellationToken);

        logger.LogInformation("Unit {UnitId} was updated.", unit.Id);

        return MapToResponse(unit);
    }

    public async Task DeleteAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        await using var transaction = await BeginTransactionIfRelationalAsync(cancellationToken);
        await LockUnitAsync(id, cancellationToken);

        var unit = await dbContext.Units
            .SingleOrDefaultAsync(
                unit => unit.Id == id && unit.IsActive,
                cancellationToken)
            ?? throw new NotFoundException($"Unit '{id}' was not found.");

        var isUsedByProduct = await dbContext.Products
            .AsNoTracking()
            .AnyAsync(product => product.UnitId == id, cancellationToken);

        if (isUsedByProduct)
        {
            logger.LogWarning(
                "Deactivation was rejected for unit {UnitId} because products reference it.",
                unit.Id);

            throw new ConflictException(
                "Unit cannot be deactivated because products reference it.");
        }

        unit.IsActive = false;
        await dbContext.SaveChangesAsync(cancellationToken);

        if (transaction is not null)
        {
            await transaction.CommitAsync(cancellationToken);
        }

        logger.LogInformation("Unit {UnitId} was deactivated.", unit.Id);
    }

    private async Task<IDbContextTransaction?> BeginTransactionIfRelationalAsync(
        CancellationToken cancellationToken)
    {
        return dbContext.Database.IsRelational()
            ? await dbContext.Database.BeginTransactionAsync(cancellationToken)
            : null;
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

    private async Task EnsureNameIsUniqueAsync(
        string name,
        Guid? excludedUnitId,
        CancellationToken cancellationToken)
    {
        var nameExists = await dbContext.Units
            .AsNoTracking()
            .AnyAsync(
                unit => unit.Name == name
                    && (!excludedUnitId.HasValue || unit.Id != excludedUnitId.Value),
                cancellationToken);

        if (nameExists)
        {
            logger.LogWarning("A unit name conflict was detected.");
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
                ConstraintName: "ux_units_name"
            })
        {
            logger.LogWarning(
                exception,
                "The unit name unique constraint {ConstraintName} was violated.",
                "ux_units_name");

            throw CreateNameConflictException();
        }
    }

    private static ConflictException CreateNameConflictException() =>
        new(
            "Unit name already exists.",
            new Dictionary<string, string[]>
            {
                [nameof(CreateUnitRequest.Name)] = ["Unit name must be unique."]
            });

    private static UnitResponse MapToResponse(Unit unit) =>
        new(
            unit.Id,
            unit.Name,
            unit.Symbol,
            unit.IsActive);

    private static string? NormalizeOptional(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
