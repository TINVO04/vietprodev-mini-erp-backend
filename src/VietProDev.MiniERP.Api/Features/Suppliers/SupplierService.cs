using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using VietProDev.MiniERP.Api.Common.Exceptions;
using VietProDev.MiniERP.Api.Data;
using VietProDev.MiniERP.Api.Data.Entities;
using VietProDev.MiniERP.Api.Features.Suppliers.Dtos;

namespace VietProDev.MiniERP.Api.Features.Suppliers;

public sealed class SupplierService(
    AppDbContext dbContext,
    ILogger<SupplierService> logger) : ISupplierService
{
    public async Task<SupplierResponse> CreateAsync(
        CreateSupplierRequest request,
        CancellationToken cancellationToken = default)
    {
        var phone = NormalizeOptional(request.Phone);
        await EnsurePhoneIsUniqueAsync(phone, null, cancellationToken);

        var now = DateTimeOffset.UtcNow;
        var supplier = new Supplier
        {
            Id = Guid.NewGuid(),
            Name = request.Name.Trim(),
            Email = NormalizeEmail(request.Email),
            Phone = phone,
            Address = NormalizeOptional(request.Address),
            IsActive = true,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };

        dbContext.Suppliers.Add(supplier);
        await SaveChangesHandlingPhoneConflictAsync(cancellationToken);

        logger.LogInformation("Supplier {SupplierId} was created.", supplier.Id);

        return MapToResponse(supplier);
    }

    public async Task<IReadOnlyList<SupplierResponse>> GetAllAsync(
        CancellationToken cancellationToken = default)
    {
        return await dbContext.Suppliers
            .AsNoTracking()
            .Where(supplier => supplier.IsActive)
            .OrderBy(supplier => supplier.Name)
            .ThenBy(supplier => supplier.Id)
            .Select(supplier => new SupplierResponse(
                supplier.Id,
                supplier.Name,
                supplier.Email,
                supplier.Phone,
                supplier.Address,
                supplier.IsActive,
                supplier.CreatedAtUtc,
                supplier.UpdatedAtUtc))
            .ToListAsync(cancellationToken);
    }

    public async Task<SupplierResponse> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var supplier = await dbContext.Suppliers
            .AsNoTracking()
            .Where(supplier => supplier.Id == id && supplier.IsActive)
            .Select(supplier => new SupplierResponse(
                supplier.Id,
                supplier.Name,
                supplier.Email,
                supplier.Phone,
                supplier.Address,
                supplier.IsActive,
                supplier.CreatedAtUtc,
                supplier.UpdatedAtUtc))
            .SingleOrDefaultAsync(cancellationToken);

        return supplier ?? throw new NotFoundException($"Supplier '{id}' was not found.");
    }

    public async Task<SupplierResponse> UpdateAsync(
        Guid id,
        UpdateSupplierRequest request,
        CancellationToken cancellationToken = default)
    {
        var supplier = await dbContext.Suppliers
            .SingleOrDefaultAsync(
                supplier => supplier.Id == id && supplier.IsActive,
                cancellationToken)
            ?? throw new NotFoundException($"Supplier '{id}' was not found.");

        var phone = NormalizeOptional(request.Phone);
        await EnsurePhoneIsUniqueAsync(phone, id, cancellationToken);

        supplier.Name = request.Name.Trim();
        supplier.Email = NormalizeEmail(request.Email);
        supplier.Phone = phone;
        supplier.Address = NormalizeOptional(request.Address);
        supplier.UpdatedAtUtc = DateTimeOffset.UtcNow;

        await SaveChangesHandlingPhoneConflictAsync(cancellationToken);

        logger.LogInformation("Supplier {SupplierId} was updated.", supplier.Id);

        return MapToResponse(supplier);
    }

    public async Task DeleteAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        await using var transaction = await BeginTransactionIfRelationalAsync(cancellationToken);
        await LockSupplierAsync(id, cancellationToken);

        var supplier = await dbContext.Suppliers
            .SingleOrDefaultAsync(
                supplier => supplier.Id == id && supplier.IsActive,
                cancellationToken)
            ?? throw new NotFoundException($"Supplier '{id}' was not found.");

        var hasPurchaseOrders = await dbContext.PurchaseOrders
            .AsNoTracking()
            .AnyAsync(order => order.SupplierId == id, cancellationToken);

        if (hasPurchaseOrders)
        {
            logger.LogWarning(
                "Deactivation was rejected for supplier {SupplierId} because purchase orders reference it.",
                supplier.Id);

            throw new ConflictException(
                "Supplier cannot be deactivated because purchase orders reference it.");
        }

        supplier.IsActive = false;
        supplier.UpdatedAtUtc = DateTimeOffset.UtcNow;

        await dbContext.SaveChangesAsync(cancellationToken);

        if (transaction is not null)
        {
            await transaction.CommitAsync(cancellationToken);
        }

        logger.LogInformation("Supplier {SupplierId} was deactivated.", supplier.Id);
    }

    private async Task<IDbContextTransaction?> BeginTransactionIfRelationalAsync(
        CancellationToken cancellationToken)
    {
        return dbContext.Database.IsRelational()
            ? await dbContext.Database.BeginTransactionAsync(cancellationToken)
            : null;
    }

    private async Task LockSupplierAsync(
        Guid supplierId,
        CancellationToken cancellationToken)
    {
        if (!dbContext.Database.IsRelational())
        {
            return;
        }

        await dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT id FROM suppliers WHERE id = {supplierId} FOR UPDATE",
            cancellationToken);
    }

    private async Task EnsurePhoneIsUniqueAsync(
        string? phone,
        Guid? excludedSupplierId,
        CancellationToken cancellationToken)
    {
        if (phone is null)
        {
            return;
        }

        var phoneExists = await dbContext.Suppliers
            .AsNoTracking()
            .AnyAsync(
                supplier => supplier.Phone == phone
                    && (!excludedSupplierId.HasValue || supplier.Id != excludedSupplierId.Value),
                cancellationToken);

        if (phoneExists)
        {
            logger.LogWarning("A supplier phone conflict was detected.");

            throw CreatePhoneConflictException();
        }
    }

    private async Task SaveChangesHandlingPhoneConflictAsync(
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
                ConstraintName: "ux_suppliers_phone"
            })
        {
            logger.LogWarning(
                exception,
                "The supplier phone unique constraint {ConstraintName} was violated.",
                "ux_suppliers_phone");

            throw CreatePhoneConflictException();
        }
    }

    private static ConflictException CreatePhoneConflictException() =>
        new(
            "Supplier phone already exists.",
            new Dictionary<string, string[]>
            {
                [nameof(CreateSupplierRequest.Phone)] = ["Supplier phone must be unique."]
            });

    private static SupplierResponse MapToResponse(Supplier supplier) =>
        new(
            supplier.Id,
            supplier.Name,
            supplier.Email,
            supplier.Phone,
            supplier.Address,
            supplier.IsActive,
            supplier.CreatedAtUtc,
            supplier.UpdatedAtUtc);

    private static string? NormalizeEmail(string? value) =>
        NormalizeOptional(value)?.ToLowerInvariant();

    private static string? NormalizeOptional(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
