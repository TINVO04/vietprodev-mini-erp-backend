using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using VietProDev.MiniERP.Api.Common.Exceptions;
using VietProDev.MiniERP.Api.Data;
using VietProDev.MiniERP.Api.Data.Entities;
using VietProDev.MiniERP.Api.Features.Auth.Dtos;

namespace VietProDev.MiniERP.Api.Features.Auth;

public sealed class AuthService(
    AppDbContext dbContext,
    IPasswordHasher<User> passwordHasher,
    ILogger<AuthService> logger) : IAuthService
{
    public async Task<UserProfileResponse> RegisterAsync(
        RegisterRequest request,
        CancellationToken cancellationToken = default)
    {
        var normalizedEmail = NormalizeEmail(request.Email);
        await EnsureEmailIsUniqueAsync(normalizedEmail, cancellationToken);

        var now = DateTimeOffset.UtcNow;
        var user = new User
        {
            Id = Guid.NewGuid(),
            Email = normalizedEmail,
            IsActive = true,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };

        user.PasswordHash = passwordHasher.HashPassword(user, request.Password);

        dbContext.Users.Add(user);
        await SaveChangesHandlingEmailConflictAsync(cancellationToken);

        logger.LogInformation("User {UserId} was registered.", user.Id);

        return new UserProfileResponse(
            user.Id,
            user.Email,
            [],
            user.CreatedAtUtc);
    }

    private async Task EnsureEmailIsUniqueAsync(
        string normalizedEmail,
        CancellationToken cancellationToken)
    {
        var emailExists = await dbContext.Users
            .AsNoTracking()
            .AnyAsync(user => user.Email == normalizedEmail, cancellationToken);

        if (emailExists)
        {
            logger.LogWarning("A user email conflict was detected during registration.");
            throw CreateEmailConflictException();
        }
    }

    private async Task SaveChangesHandlingEmailConflictAsync(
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
                ConstraintName: "ux_users_email"
            })
        {
            logger.LogWarning(
                exception,
                "The user email unique constraint {ConstraintName} was violated during registration.",
                "ux_users_email");

            throw CreateEmailConflictException();
        }
    }

    private static ConflictException CreateEmailConflictException() =>
        new(
            "User email already exists.",
            new Dictionary<string, string[]>
            {
                [nameof(RegisterRequest.Email)] = ["Email must be unique."]
            });

    private static string NormalizeEmail(string email) =>
        email.Trim().ToLowerInvariant();
}
