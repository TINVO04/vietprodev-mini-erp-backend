using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using VietProDev.MiniERP.Api.Common.Exceptions;
using VietProDev.MiniERP.Api.Data;
using VietProDev.MiniERP.Api.Data.Entities;
using VietProDev.MiniERP.Api.Features.Auth;
using VietProDev.MiniERP.Api.Features.Auth.Dtos;

namespace VietProDev.MiniERP.Api.Tests;

public sealed class AuthServiceTests
{
    [Fact]
    public async Task RegisterAsync_ValidRequest_CreatesActiveUserWithHashedPassword()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var passwordHasher = new PasswordHasher<User>();
        var service = CreateService(dbContext, passwordHasher);
        const string password = "StrongPassword123!";

        var result = await service.RegisterAsync(
            new RegisterRequest("  Staff@Example.COM  ", password));

        var persistedUser = await dbContext.Users.SingleAsync();
        var verificationResult = passwordHasher.VerifyHashedPassword(
            persistedUser,
            persistedUser.PasswordHash,
            password);

        Assert.Equal(persistedUser.Id, result.Id);
        Assert.Equal("staff@example.com", result.Email);
        Assert.Empty(result.Roles);
        Assert.True(persistedUser.IsActive);
        Assert.Equal("staff@example.com", persistedUser.Email);
        Assert.NotEqual(password, persistedUser.PasswordHash);
        Assert.NotEqual(PasswordVerificationResult.Failed, verificationResult);
    }

    [Fact]
    public async Task RegisterAsync_DuplicateNormalizedEmail_ThrowsConflictException()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var service = CreateService(dbContext, new PasswordHasher<User>());

        await service.RegisterAsync(
            new RegisterRequest("staff@example.com", "StrongPassword123!"));

        var exception = await Assert.ThrowsAsync<ConflictException>(() =>
            service.RegisterAsync(
                new RegisterRequest("  STAFF@EXAMPLE.COM  ", "AnotherPassword123!")));

        Assert.Equal("User email already exists.", exception.Message);
        Assert.Equal(1, await dbContext.Users.CountAsync());
    }

    [Fact]
    public async Task RegisterAsync_ResponseContract_DoesNotExposePasswordHash()
    {
        await using var dbContext = TestDbContextFactory.Create();
        var service = CreateService(dbContext, new PasswordHasher<User>());

        var result = await service.RegisterAsync(
            new RegisterRequest("staff@example.com", "StrongPassword123!"));

        var propertyNames = result.GetType()
            .GetProperties()
            .Select(property => property.Name)
            .ToArray();

        Assert.DoesNotContain(propertyNames, name =>
            name.Contains("Password", StringComparison.OrdinalIgnoreCase));
    }

    private static AuthService CreateService(
        AppDbContext dbContext,
        IPasswordHasher<User> passwordHasher) =>
        new(
            dbContext,
            passwordHasher,
            new UnexpectedTokenService(),
            NullLogger<AuthService>.Instance);

    private sealed class UnexpectedTokenService : ITokenService
    {
        public AuthTokenResponse CreateAccessToken(
            User user,
            IReadOnlyCollection<string> roles) =>
            throw new InvalidOperationException(
                "Token creation is not expected during registration tests.");
    }
}
