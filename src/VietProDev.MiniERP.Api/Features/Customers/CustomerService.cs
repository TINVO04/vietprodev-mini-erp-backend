using Microsoft.EntityFrameworkCore;
using Npgsql;
using VietProDev.MiniERP.Api.Data;
using VietProDev.MiniERP.Api.Data.Entities;
using VietProDev.MiniERP.Api.Common.Exceptions;
using VietProDev.MiniERP.Api.Features.Customers.Dtos;

namespace VietProDev.MiniERP.Api.Features.Customers;

public sealed class CustomerService(AppDbContext dbContext) : ICustomerService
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
            Email = NormalizeOptional(request.Email),
            Phone = phone,
            Address = NormalizeOptional(request.Address),
            IsActive = true,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };

        dbContext.Customers.Add(customer);
        await SaveChangesHandlingPhoneConflictAsync(cancellationToken);

        return MapToResponse(customer);
    }

    public async Task<IReadOnlyList<CustomerResponse>> GetAllAsync(
        CancellationToken cancellationToken = default)
    {
        return await dbContext.Customers
            .AsNoTracking()
            .OrderBy(customer => customer.Name)
            .ThenBy(customer => customer.Id)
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
    }

    public async Task<CustomerResponse> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var customer = await dbContext.Customers
            .AsNoTracking()
            .Where(customer => customer.Id == id)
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
            .SingleOrDefaultAsync(customer => customer.Id == id, cancellationToken)
            ?? throw new NotFoundException($"Customer '{id}' was not found.");

        var phone = NormalizeOptional(request.Phone);
        await EnsurePhoneIsUniqueAsync(phone, id, cancellationToken);

        customer.Name = request.Name.Trim();
        customer.Email = NormalizeOptional(request.Email);
        customer.Phone = phone;
        customer.Address = NormalizeOptional(request.Address);
        customer.UpdatedAtUtc = DateTimeOffset.UtcNow;

        await SaveChangesHandlingPhoneConflictAsync(cancellationToken);

        return MapToResponse(customer);
    }

    public async Task DeleteAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var customer = await dbContext.Customers
            .SingleOrDefaultAsync(customer => customer.Id == id, cancellationToken)
            ?? throw new NotFoundException($"Customer '{id}' was not found.");

        var hasSalesOrders = await dbContext.SalesOrders
            .AsNoTracking()
            .AnyAsync(order => order.CustomerId == id, cancellationToken);

        if (hasSalesOrders)
        {
            throw new ConflictException("Customer cannot be deleted because sales orders reference it.");
        }

        dbContext.Customers.Remove(customer);

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception)
            when (exception.InnerException is PostgresException
            {
                SqlState: PostgresErrorCodes.ForeignKeyViolation
            })
        {
            throw new ConflictException(
                "Customer cannot be deleted because sales orders reference it.");
        }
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
            throw CreatePhoneConflictException();
        }
    }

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

    private static string? NormalizeOptional(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
