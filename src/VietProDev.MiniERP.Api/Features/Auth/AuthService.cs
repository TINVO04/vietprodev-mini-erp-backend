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
    ITokenService tokenService,
    ILogger<AuthService> logger) : IAuthService
{
    private const string InvalidCredentialsMessage = "Email or password is invalid.";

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

    public async Task<AuthTokenResponse> LoginAsync(
        LoginRequest request,
        CancellationToken cancellationToken = default)
    {
        var normalizedEmail = NormalizeEmail(request.Email);
        var user = await dbContext.Users
            .Include(candidate => candidate.UserRoles)
            .ThenInclude(userRole => userRole.Role)
            .SingleOrDefaultAsync(
                candidate => candidate.Email == normalizedEmail,
                cancellationToken);

        if (user is null || !user.IsActive)
        {
            logger.LogWarning("A login attempt was rejected because the credentials were invalid.");
            throw CreateInvalidCredentialsException();
        }

        var verificationResult = passwordHasher.VerifyHashedPassword(
            user,
            user.PasswordHash,
            request.Password);

        if (verificationResult == PasswordVerificationResult.Failed)
        {
            logger.LogWarning("A login attempt was rejected because the credentials were invalid.");
            throw CreateInvalidCredentialsException();
        }

        if (verificationResult == PasswordVerificationResult.SuccessRehashNeeded)
        {
            user.PasswordHash = passwordHasher.HashPassword(user, request.Password);
            user.UpdatedAtUtc = DateTimeOffset.UtcNow;
            await dbContext.SaveChangesAsync(cancellationToken);

            logger.LogInformation(
                "The password hash for user {UserId} was upgraded during login.",
                user.Id);
        }

        var roles = user.UserRoles
            .Select(userRole => userRole.Role.Name)
            .OrderBy(roleName => roleName, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        logger.LogInformation("User {UserId} logged in successfully.", user.Id);

        return tokenService.CreateAccessToken(user, roles);
    }

    public async Task<UserProfileResponse> GetProfileAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        var user = await dbContext.Users
            .AsNoTracking()
            .Where(candidate => candidate.Id == userId && candidate.IsActive)
            .Select(candidate => new UserProfileResponse(
                candidate.Id,
                candidate.Email,
                candidate.UserRoles
                    .Select(userRole => userRole.Role.Name)
                    .OrderBy(roleName => roleName)
                    .ToArray(),
                candidate.CreatedAtUtc))
            .SingleOrDefaultAsync(cancellationToken);

        if (user is null)
        {
            throw new UnauthorizedException("The authenticated user is not available.");
        }

        return user;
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

    private static UnauthorizedException CreateInvalidCredentialsException() =>
        new(InvalidCredentialsMessage);

    private static string NormalizeEmail(string email) =>
        email.Trim().ToLowerInvariant();
}
