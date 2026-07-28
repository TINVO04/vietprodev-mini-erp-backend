using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using VietProDev.MiniERP.Api.Common.Exceptions;
using VietProDev.MiniERP.Api.Data;
using VietProDev.MiniERP.Api.Data.Entities;
using VietProDev.MiniERP.Api.Features.Auth;
using VietProDev.MiniERP.Api.Features.Auth.Dtos;

namespace VietProDev.MiniERP.Api.Tests;

public sealed class AuthLoginServiceTests
{
    [Fact]
    public async Task LoginAsync_ValidCredentials_ReturnsTokenWithUserRoles()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var passwordHasher = new PasswordHasher<User>();
        var tokenService = new RecordingTokenService();
        var user = await SeedUserAsync(
            dbContext,
            passwordHasher,
            email: "staff@example.com",
            password: "StrongPassword123!",
            isActive: true,
            roles: ["Admin", "Staff"]);
        var service = CreateService(dbContext, passwordHasher, tokenService);

        var result = await service.LoginAsync(
            new LoginRequest("  STAFF@EXAMPLE.COM  ", "StrongPassword123!"));

        Assert.Equal("generated-token", result.AccessToken);
        Assert.Equal(user.Id, tokenService.User?.Id);
        Assert.Equal(user.Email, tokenService.User?.Email);
        Assert.Equal(["Admin", "Staff"], tokenService.Roles);
    }

    [Fact]
    public async Task LoginAsync_WrongPassword_ThrowsUnauthorizedException()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var passwordHasher = new PasswordHasher<User>();
        await SeedUserAsync(
            dbContext,
            passwordHasher,
            email: "staff@example.com",
            password: "StrongPassword123!",
            isActive: true);
        var service = CreateService(dbContext, passwordHasher, new RecordingTokenService());

        var exception = await Assert.ThrowsAsync<UnauthorizedException>(() =>
            service.LoginAsync(new LoginRequest("staff@example.com", "WrongPassword123!")));

        Assert.Equal("Email or password is invalid.", exception.Message);
    }

    [Fact]
    public async Task LoginAsync_UnknownEmail_UsesSameUnauthorizedMessageAsWrongPassword()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var passwordHasher = new PasswordHasher<User>();
        var service = CreateService(dbContext, passwordHasher, new RecordingTokenService());

        var exception = await Assert.ThrowsAsync<UnauthorizedException>(() =>
            service.LoginAsync(new LoginRequest("unknown@example.com", "StrongPassword123!")));

        Assert.Equal("Email or password is invalid.", exception.Message);
    }

    [Fact]
    public async Task LoginAsync_InactiveUser_ThrowsUnauthorizedException()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var passwordHasher = new PasswordHasher<User>();
        await SeedUserAsync(
            dbContext,
            passwordHasher,
            email: "inactive@example.com",
            password: "StrongPassword123!",
            isActive: false);
        var service = CreateService(dbContext, passwordHasher, new RecordingTokenService());

        var exception = await Assert.ThrowsAsync<UnauthorizedException>(() =>
            service.LoginAsync(new LoginRequest("inactive@example.com", "StrongPassword123!")));

        Assert.Equal("Email or password is invalid.", exception.Message);
    }

    [Fact]
    public async Task LoginAsync_HashNeedsUpgrade_RehashesAndPersistsPassword()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var passwordHasher = new RehashingPasswordHasher();
        var user = await SeedUserAsync(
            dbContext,
            passwordHasher,
            email: "staff@example.com",
            password: "StrongPassword123!",
            isActive: true);
        var originalHash = user.PasswordHash;
        var originalUpdatedAtUtc = user.UpdatedAtUtc;
        var service = CreateService(dbContext, passwordHasher, new RecordingTokenService());

        await service.LoginAsync(
            new LoginRequest("staff@example.com", "StrongPassword123!"));

        var persistedUser = await dbContext.Users.SingleAsync();
        Assert.NotEqual(originalHash, persistedUser.PasswordHash);
        Assert.True(persistedUser.UpdatedAtUtc >= originalUpdatedAtUtc);
        Assert.Equal(2, passwordHasher.HashCallCount);
    }

    [Fact]
    public async Task LoginAsync_UnknownEmail_DoesNotCreateToken()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var passwordHasher = new PasswordHasher<User>();
        var tokenService = new RecordingTokenService();
        var service = CreateService(dbContext, passwordHasher, tokenService);

        await Assert.ThrowsAsync<UnauthorizedException>(() =>
            service.LoginAsync(new LoginRequest("unknown@example.com", "StrongPassword123!")));

        Assert.Null(tokenService.User);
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

    private static async Task<User> SeedUserAsync(
        AppDbContext dbContext,
        IPasswordHasher<User> passwordHasher,
        string email,
        string password,
        bool isActive,
        IReadOnlyCollection<string>? roles = null)
    {
        var now = DateTimeOffset.UtcNow;
        var user = new User
        {
            Id = Guid.NewGuid(),
            Email = email,
            IsActive = isActive,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };
        user.PasswordHash = passwordHasher.HashPassword(user, password);

        foreach (var roleName in roles ?? [])
        {
            var role = new Role
            {
                Id = Guid.NewGuid(),
                Name = roleName
            };
            user.UserRoles.Add(new UserRole
            {
                UserId = user.Id,
                User = user,
                RoleId = role.Id,
                Role = role,
                AssignedAtUtc = now
            });
        }

        dbContext.Users.Add(user);
        await dbContext.SaveChangesAsync();

        return user;
    }

    private sealed class RehashingPasswordHasher : IPasswordHasher<User>
    {
        private int hashCallCount;

        public int HashCallCount => hashCallCount;

        public string HashPassword(User user, string password) =>
            $"hash-{Interlocked.Increment(ref hashCallCount)}-{password}";

        public PasswordVerificationResult VerifyHashedPassword(
            User user,
            string hashedPassword,
            string providedPassword) =>
            hashedPassword.EndsWith($"-{providedPassword}", StringComparison.Ordinal)
                ? PasswordVerificationResult.SuccessRehashNeeded
                : PasswordVerificationResult.Failed;
    }

    private sealed class RecordingTokenService : ITokenService
    {
        public User? User { get; private set; }

        public IReadOnlyCollection<string> Roles { get; private set; } = [];

        public AuthTokenResponse CreateAccessToken(
            User user,
            IReadOnlyCollection<string> roles)
        {
            User = user;
            Roles = roles;

            return new AuthTokenResponse(
                "generated-token",
                "Bearer",
                DateTimeOffset.UtcNow.AddHours(1));
        }
    }
}
