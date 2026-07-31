using Microsoft.EntityFrameworkCore;
using VietProDev.MiniERP.Api.Common.Pagination;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using VietProDev.MiniERP.Api.Data;
using VietProDev.MiniERP.Api.Data.Entities;
using VietProDev.MiniERP.Api.Common.Exceptions;
using VietProDev.MiniERP.Api.Features.Customers.Dtos;

namespace VietProDev.MiniERP.Api.Features.Customers;

public sealed class CustomerService(
    AppDbContext dbContext,
    ILogger<CustomerService> logger) : ICustomerService
{
    public async Task<CustomerResponse> CreateAsync(
        CreateCustomerRequest request,
        CancellationToken cancellationToken = default)
    {
        var phone = NormalizeOptional(request.Phone);
        await EnsurePhoneIsUniqueAsync(phone, null, cancellationToken);

        var now = DateTimeOffset.UtcNow;
        var customer = new Customer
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

        dbContext.Customers.Add(customer);
        await SaveChangesHandlingPhoneConflictAsync(cancellationToken);

        logger.LogInformation("Customer {CustomerId} was created.", customer.Id);

        return MapToResponse(customer);
    }

    public async Task<PaginatedResponse<CustomerResponse>> GetAllAsync(
        CustomerListQuery query,
        CancellationToken cancellationToken = default)
    {
        var customers = dbContext.Customers
            .AsNoTracking()
            .Where(customer => customer.IsActive);

        var search = NormalizeOptional(query.Search);
        if (search is not null)
        {
            if (dbContext.Database.IsNpgsql())
            {
                var pattern = $"%{EscapeLikePattern(search)}%";
                customers = customers.Where(customer =>
                    EF.Functions.ILike(customer.Name, pattern, "\\") ||
                    (customer.Email != null &&
                        EF.Functions.ILike(customer.Email, pattern, "\\")) ||
                    (customer.Phone != null &&
                        EF.Functions.ILike(customer.Phone, pattern, "\\")));
            }
            else
            {
                var normalizedSearch = search.ToLowerInvariant();
                customers = customers.Where(customer =>
                    customer.Name.ToLower().Contains(normalizedSearch) ||
                    (customer.Email != null &&
                        customer.Email.ToLower().Contains(normalizedSearch)) ||
                    (customer.Phone != null &&
                        customer.Phone.ToLower().Contains(normalizedSearch)));
            }
        }

        var totalItems = await customers.CountAsync(cancellationToken);
        var items = await customers
            .OrderBy(customer => customer.Name)
            .ThenBy(customer => customer.Id)
            .Skip((query.Page - 1) * query.Limit)
            .Take(query.Limit)
            .Select(customer => new CustomerResponse(
                customer.Id,
                customer.Name,
                customer.Email,
                customer.Phone,
                customer.Address,
                customer.IsActive,
                customer.CreatedAtUtc,
                customer.UpdatedAtUtc))
            .ToListAsync(cancellationToken);

        return PaginatedResponse<CustomerResponse>.Create(
            items,
            query.Page,
            query.Limit,
            totalItems);
    }

    public async Task<CustomerResponse> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var customer = await dbContext.Customers
            .AsNoTracking()
            .Where(customer => customer.Id == id && customer.IsActive)
            .Select(customer => new CustomerResponse(
                customer.Id,
                customer.Name,
                customer.Email,
                customer.Phone,
                customer.Address,
                customer.IsActive,
                customer.CreatedAtUtc,
                customer.UpdatedAtUtc))
            .SingleOrDefaultAsync(cancellationToken);

        return customer ?? throw new NotFoundException($"Customer '{id}' was not found.");
    }

    public async Task<CustomerResponse> UpdateAsync(
        Guid id,
        UpdateCustomerRequest request,
        CancellationToken cancellationToken = default)
    {
        var customer = await dbContext.Customers
            .SingleOrDefaultAsync(
                customer => customer.Id == id && customer.IsActive,
                cancellationToken)
            ?? throw new NotFoundException($"Customer '{id}' was not found.");

        var phone = NormalizeOptional(request.Phone);
        await EnsurePhoneIsUniqueAsync(phone, id, cancellationToken);

        customer.Name = request.Name.Trim();
        customer.Email = NormalizeEmail(request.Email);
        customer.Phone = phone;
        customer.Address = NormalizeOptional(request.Address);
        customer.UpdatedAtUtc = DateTimeOffset.UtcNow;

        await SaveChangesHandlingPhoneConflictAsync(cancellationToken);

        logger.LogInformation("Customer {CustomerId} was updated.", customer.Id);

        return MapToResponse(customer);
    }

    public async Task DeleteAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        await using var transaction = await BeginTransactionIfRelationalAsync(cancellationToken);
        await LockCustomerAsync(id, cancellationToken);

        var customer = await dbContext.Customers
            .SingleOrDefaultAsync(
                customer => customer.Id == id && customer.IsActive,
                cancellationToken)
            ?? throw new NotFoundException($"Customer '{id}' was not found.");

        var hasSalesOrders = await dbContext.SalesOrders
            .AsNoTracking()
            .AnyAsync(order => order.CustomerId == id, cancellationToken);

        if (hasSalesOrders)
        {
            logger.LogWarning(
                "Deactivation was rejected for customer {CustomerId} because sales orders reference it.",
                customer.Id);

            throw new ConflictException("Customer cannot be deactivated because sales orders reference it.");
        }

        customer.IsActive = false;
        customer.UpdatedAtUtc = DateTimeOffset.UtcNow;

        await dbContext.SaveChangesAsync(cancellationToken);

        if (transaction is not null)
        {
            await transaction.CommitAsync(cancellationToken);
        }

        logger.LogInformation("Customer {CustomerId} was deactivated.", customer.Id);
    }

    private async Task<IDbContextTransaction?> BeginTransactionIfRelationalAsync(
        CancellationToken cancellationToken)
    {
        return dbContext.Database.IsRelational()
            ? await dbContext.Database.BeginTransactionAsync(cancellationToken)
            : null;
    }

    private async Task LockCustomerAsync(
        Guid customerId,
        CancellationToken cancellationToken)
    {
        if (!dbContext.Database.IsRelational())
        {
            return;
        }

        await dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT id FROM customers WHERE id = {customerId} FOR UPDATE",
            cancellationToken);
    }

    private async Task EnsurePhoneIsUniqueAsync(
        string? phone,
        Guid? excludedCustomerId,
        CancellationToken cancellationToken)
    {
        if (phone is null)
        {
            return;
        }

        var phoneExists = await dbContext.Customers
            .AsNoTracking()
            .AnyAsync(
                customer => customer.Phone == phone
                    && (!excludedCustomerId.HasValue || customer.Id != excludedCustomerId.Value),
                cancellationToken);

        if (phoneExists)
        {
            logger.LogWarning("A customer phone conflict was detected.");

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
                ConstraintName: "ux_customers_phone"
            })
        {
            logger.LogWarning(
                exception,
                "The customer phone unique constraint {ConstraintName} was violated.",
                "ux_customers_phone");

            throw CreatePhoneConflictException();
        }
    }

    private static string EscapeLikePattern(string value) =>
        value
            .Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("%", "\\%", StringComparison.Ordinal)
            .Replace("_", "\\_", StringComparison.Ordinal);

    private static ConflictException CreatePhoneConflictException() =>
        new(
            "Customer phone already exists.",
            new Dictionary<string, string[]>
            {
                [nameof(CreateCustomerRequest.Phone)] = ["Customer phone must be unique."]
            });

    private static CustomerResponse MapToResponse(Customer customer) =>
        new(
            customer.Id,
            customer.Name,
            customer.Email,
            customer.Phone,
            customer.Address,
            customer.IsActive,
            customer.CreatedAtUtc,
            customer.UpdatedAtUtc);

    private static string? NormalizeEmail(string? value) =>
        NormalizeOptional(value)?.ToLowerInvariant();

    private static string? NormalizeOptional(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
