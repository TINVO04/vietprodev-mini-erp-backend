using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using VietProDev.MiniERP.Api.Common.Authorization;
using VietProDev.MiniERP.Api.Common.Exceptions;
using VietProDev.MiniERP.Api.Data;
using VietProDev.MiniERP.Api.Data.Entities;
using VietProDev.MiniERP.Api.Features.Auth;
using VietProDev.MiniERP.Api.Features.Auth.Dtos;
using VietProDev.MiniERP.Api.Features.Users;
using VietProDev.MiniERP.Api.Features.Users.Dtos;

namespace VietProDev.MiniERP.Api.Tests.Integration.Auth;

public sealed class AuthPostgreSqlIntegrationTests
{
    private const string ConnectionStringEnvironmentVariable =
        "InventoryIntegrationTests__ConnectionString";
    private const string Issuer = "VietProDev.MiniERP.PostgreSqlTests";
    private const string Audience = "VietProDev.MiniERP.PostgreSqlTests.Client";
    private const string SigningKey =
        "postgresql-integration-test-signing-key-with-at-least-32-bytes";

    [PostgreSqlFact]
    public async Task RegisterAndLoginAsync_ConcurrentNormalizedEmail_UsesDatabaseConstraintAndReturnsValidToken()
    {
        var suffix = Guid.NewGuid().ToString("N");
        var normalizedEmail = $"auth-postgresql-{suffix}@example.com";
        const string password = "StrongPassword123!";

        await using (var migrationDbContext = CreateDbContext())
        {
            await migrationDbContext.Database.MigrateAsync();
        }

        try
        {
            using var passwordHasher = new SynchronizingPasswordHasher(participantCount: 2);
            await using var firstDbContext = CreateDbContext();
            await using var secondDbContext = CreateDbContext();
            var firstService = CreateService(firstDbContext, passwordHasher, CreateTokenService());
            var secondService = CreateService(secondDbContext, passwordHasher, CreateTokenService());

            var attempts = await Task.WhenAll(
                CaptureRegistrationAsync(() => firstService.RegisterAsync(
                    new RegisterRequest($"  {normalizedEmail.ToUpperInvariant()}  ", password))),
                CaptureRegistrationAsync(() => secondService.RegisterAsync(
                    new RegisterRequest(normalizedEmail, password))));

            var successfulAttempt = Assert.Single(
                attempts,
                attempt => attempt.Profile is not null && attempt.Exception is null);
            var conflictingAttempt = Assert.Single(
                attempts,
                attempt => attempt.Profile is null && attempt.Exception is ConflictException);

            Assert.Equal(normalizedEmail, successfulAttempt.Profile!.Email);
            Assert.Equal("User email already exists.", conflictingAttempt.Exception!.Message);

            await using var verificationDbContext = CreateDbContext();
            var users = await verificationDbContext.Users
                .AsNoTracking()
                .Where(user => user.Email == normalizedEmail)
                .ToListAsync();
            var storedUser = Assert.Single(users);

            Assert.Equal(successfulAttempt.Profile.Id, storedUser.Id);
            Assert.NotEqual(password, storedUser.PasswordHash);
            Assert.NotEqual(
                PasswordVerificationResult.Failed,
                new PasswordHasher<User>().VerifyHashedPassword(
                    storedUser,
                    storedUser.PasswordHash,
                    password));

            await using var loginDbContext = CreateDbContext();
            var loginService = CreateService(
                loginDbContext,
                new PasswordHasher<User>(),
                CreateTokenService());
            var token = await loginService.LoginAsync(
                new LoginRequest($"  {normalizedEmail.ToUpperInvariant()}  ", password));
            var principal = ValidateToken(token.AccessToken);

            Assert.Equal("Bearer", token.TokenType);
            Assert.Equal(
                storedUser.Id.ToString(),
                principal.FindFirstValue(ClaimTypes.NameIdentifier));
            Assert.Equal(
                normalizedEmail,
                principal.FindFirstValue(ClaimTypes.Email));
        }
        finally
        {
            await CleanupUserAsync(normalizedEmail);
        }
    }

    [PostgreSqlFact]
    public async Task CanonicalSystemRoles_AreSeededByMigration()
    {
        await using var dbContext = CreateDbContext();
        await dbContext.Database.MigrateAsync();

        var roles = await dbContext.Roles
            .AsNoTracking()
            .Where(role => SystemRoles.All.Contains(role.Name))
            .OrderBy(role => role.Name)
            .Select(role => role.Name)
            .ToListAsync();

        Assert.Equal(SystemRoles.All.OrderBy(role => role), roles);
        Assert.Equal(SystemRoles.All.Count, roles.Distinct().Count());
    }

    [PostgreSqlFact]
    public async Task AssignRoleAsync_ConcurrentDuplicateAssignment_RemainsIdempotent()
    {
        var suffix = Guid.NewGuid().ToString("N");
        var email = $"role-postgresql-{suffix}@example.com";
        Guid userId;
        Guid roleId;

        await using (var seedDbContext = CreateDbContext())
        {
            await seedDbContext.Database.MigrateAsync();
            roleId = await seedDbContext.Roles
                .Where(role => role.Name == SystemRoles.Staff)
                .Select(role => role.Id)
                .SingleAsync();
            userId = Guid.NewGuid();
            var now = DateTimeOffset.UtcNow;
            seedDbContext.Users.Add(new User
            {
                Id = userId,
                Email = email,
                PasswordHash = "NOT_USED_BY_THIS_TEST",
                IsActive = true,
                CreatedAtUtc = now,
                UpdatedAtUtc = now
            });
            await seedDbContext.SaveChangesAsync();
        }

        try
        {
            using var interceptor = new SynchronizingSaveChangesInterceptor(participantCount: 2);
            await using var firstDbContext = CreateDbContext(interceptor);
            await using var secondDbContext = CreateDbContext(interceptor);
            var firstService = new UserRoleService(
                firstDbContext,
                NullLogger<UserRoleService>.Instance);
            var secondService = new UserRoleService(
                secondDbContext,
                NullLogger<UserRoleService>.Instance);
            var request = new AssignRoleRequest(roleId);

            var results = await Task.WhenAll(
                firstService.AssignRoleAsync(userId, request),
                secondService.AssignRoleAsync(userId, request));

            Assert.All(results, result =>
            {
                Assert.Equal(userId, result.UserId);
                Assert.Equal(roleId, result.RoleId);
                Assert.Equal(SystemRoles.Staff, result.RoleName);
            });

            await using var verificationDbContext = CreateDbContext();
            Assert.Equal(
                1,
                await verificationDbContext.UserRoles.CountAsync(
                    assignment => assignment.UserId == userId && assignment.RoleId == roleId));
        }
        finally
        {
            await CleanupUserAsync(email);
        }
    }

    private static async Task<RegistrationAttempt> CaptureRegistrationAsync(
        Func<Task<UserProfileResponse>> action)
    {
        try
        {
            return new RegistrationAttempt(await action(), null);
        }
        catch (Exception exception)
        {
            return new RegistrationAttempt(null, exception);
        }
    }

    private static AuthService CreateService(
        AppDbContext dbContext,
        IPasswordHasher<User> passwordHasher,
        ITokenService tokenService) =>
        new(
            dbContext,
            passwordHasher,
            tokenService,
            NullLogger<AuthService>.Instance);

    private static JwtTokenService CreateTokenService() =>
        new(Options.Create(new JwtOptions
        {
            Issuer = Issuer,
            Audience = Audience,
            SigningKey = SigningKey,
            ExpirationMinutes = 60
        }));

    private static ClaimsPrincipal ValidateToken(string token)
    {
        var validationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = Issuer,
            ValidateAudience = true,
            ValidAudience = Audience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(
                Encoding.UTF8.GetBytes(SigningKey)),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.Zero,
            NameClaimType = ClaimTypes.NameIdentifier,
            RoleClaimType = ClaimTypes.Role
        };

        return new JwtSecurityTokenHandler().ValidateToken(
            token,
            validationParameters,
            out _);
    }

    private static AppDbContext CreateDbContext(IInterceptor? interceptor = null)
    {
        var connectionString = Environment.GetEnvironmentVariable(
            ConnectionStringEnvironmentVariable)
            ?? throw new InvalidOperationException(
                $"Environment variable '{ConnectionStringEnvironmentVariable}' is not configured.");
        var optionsBuilder = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(connectionString);

        if (interceptor is not null)
        {
            optionsBuilder.AddInterceptors(interceptor);
        }

        return new AppDbContext(optionsBuilder.Options);
    }

    private static async Task CleanupUserAsync(string normalizedEmail)
    {
        await using var dbContext = CreateDbContext();
        await dbContext.Users
            .Where(user => user.Email == normalizedEmail)
            .ExecuteDeleteAsync();
    }

    private sealed record RegistrationAttempt(
        UserProfileResponse? Profile,
        Exception? Exception);

    private sealed class SynchronizingPasswordHasher(int participantCount) :
        IPasswordHasher<User>,
        IDisposable
    {
        private readonly Barrier barrier = new(participantCount);
        private readonly PasswordHasher<User> innerHasher = new();

        public string HashPassword(User user, string password)
        {
            if (!barrier.SignalAndWait(TimeSpan.FromSeconds(10)))
            {
                throw new TimeoutException(
                    "Concurrent registration attempts did not reach the password hashing barrier.");
            }

            return innerHasher.HashPassword(user, password);
        }

        public PasswordVerificationResult VerifyHashedPassword(
            User user,
            string hashedPassword,
            string providedPassword) =>
            innerHasher.VerifyHashedPassword(user, hashedPassword, providedPassword);

        public void Dispose() => barrier.Dispose();
    }

    private sealed class SynchronizingSaveChangesInterceptor(int participantCount) :
        SaveChangesInterceptor,
        IDisposable
    {
        private readonly Barrier barrier = new(participantCount);

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            var reachedBarrier = await Task.Run(
                () => barrier.SignalAndWait(TimeSpan.FromSeconds(10), cancellationToken),
                cancellationToken);

            if (!reachedBarrier)
            {
                throw new TimeoutException(
                    "Concurrent role assignments did not reach the save barrier.");
            }

            return result;
        }

        public void Dispose() => barrier.Dispose();
    }

    private sealed class PostgreSqlFactAttribute : FactAttribute
    {
        public PostgreSqlFactAttribute()
        {
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(
                    ConnectionStringEnvironmentVariable)))
            {
                Skip = $"Set '{ConnectionStringEnvironmentVariable}' to run PostgreSQL integration tests.";
            }
        }
    }
}
