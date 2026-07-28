using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using VietProDev.MiniERP.Api.Data.Entities;
using VietProDev.MiniERP.Api.Features.Auth;

namespace VietProDev.MiniERP.Api.Tests;

public sealed class JwtTokenServiceTests
{
    private const string Issuer = "VietProDev.MiniERP.Tests";
    private const string Audience = "VietProDev.MiniERP.Tests.Client";
    private const string SigningKey = "test-signing-key-with-at-least-32-bytes";

    [Fact]
    public void CreateAccessToken_ValidUser_ReturnsSignedBearerTokenWithExpectedClaims()
    {
        var service = CreateService(expirationMinutes: 60);
        var user = CreateUser();

        var result = service.CreateAccessToken(user, ["Admin", "Staff"]);
        var principal = ValidateToken(result.AccessToken);

        Assert.Equal("Bearer", result.TokenType);
        Assert.Equal(user.Id.ToString(), principal.FindFirstValue(JwtRegisteredClaimNames.Sub));
        Assert.Equal(user.Id.ToString(), principal.FindFirstValue(ClaimTypes.NameIdentifier));
        Assert.Equal(user.Email, principal.FindFirstValue(ClaimTypes.Email));
        Assert.Contains(principal.FindAll(ClaimTypes.Role), claim => claim.Value == "Admin");
        Assert.Contains(principal.FindAll(ClaimTypes.Role), claim => claim.Value == "Staff");
        Assert.NotNull(principal.FindFirst(JwtRegisteredClaimNames.Jti));
        Assert.NotNull(principal.FindFirst(JwtRegisteredClaimNames.Iat));
    }

    [Fact]
    public void CreateAccessToken_DuplicateRoleNames_AddsEachRoleOnlyOnce()
    {
        var service = CreateService(expirationMinutes: 60);

        var result = service.CreateAccessToken(CreateUser(), ["Admin", "ADMIN"]);
        var principal = ValidateToken(result.AccessToken);

        Assert.Single(principal.FindAll(ClaimTypes.Role));
    }

    [Fact]
    public void CreateAccessToken_ConfiguredExpiration_ReturnsMatchingExpiry()
    {
        const int expirationMinutes = 45;
        var service = CreateService(expirationMinutes);
        var beforeCreation = DateTimeOffset.UtcNow.AddMinutes(expirationMinutes);

        var result = service.CreateAccessToken(CreateUser(), []);

        var afterCreation = DateTimeOffset.UtcNow.AddMinutes(expirationMinutes);
        Assert.InRange(result.ExpiresAtUtc, beforeCreation, afterCreation);
    }

    private static JwtTokenService CreateService(int expirationMinutes) =>
        new(Options.Create(new JwtOptions
        {
            Issuer = Issuer,
            Audience = Audience,
            SigningKey = SigningKey,
            ExpirationMinutes = expirationMinutes
        }));

    private static ClaimsPrincipal ValidateToken(string token)
    {
        var handler = new JwtSecurityTokenHandler
        {
            MapInboundClaims = false
        };
        var validationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = Issuer,
            ValidateAudience = true,
            ValidAudience = Audience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(SigningKey)),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.Zero,
            NameClaimType = JwtRegisteredClaimNames.Sub,
            RoleClaimType = ClaimTypes.Role
        };

        return handler.ValidateToken(token, validationParameters, out _);
    }

    private static User CreateUser() =>
        new()
        {
            Id = Guid.NewGuid(),
            Email = "staff@example.com",
            PasswordHash = "not-used-by-token-tests",
            IsActive = true,
            CreatedAtUtc = DateTimeOffset.UtcNow,
            UpdatedAtUtc = DateTimeOffset.UtcNow
        };
}
