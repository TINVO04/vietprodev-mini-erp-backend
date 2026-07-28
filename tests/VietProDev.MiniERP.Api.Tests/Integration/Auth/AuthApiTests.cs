using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using Microsoft.IdentityModel.Tokens;
using VietProDev.MiniERP.Api.Common.Responses;
using VietProDev.MiniERP.Api.Features.Auth.Dtos;

namespace VietProDev.MiniERP.Api.Tests.Integration.Auth;

public sealed class AuthApiTests
{
    private const string Issuer = "VietProDev.MiniERP.Tests";
    private const string Audience = "VietProDev.MiniERP.Tests.Client";
    private const string SigningKey = "integration-test-signing-key-with-at-least-32-bytes";
    private const string Password = "StrongPassword123!";

    [Fact]
    public async Task Register_ValidRequest_CreatesUserWithoutExposingPassword()
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync(
            "/api/auth/register",
            new RegisterRequest("  STAFF@EXAMPLE.COM  ", Password));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ApiResponse<UserProfileResponse>>();
        var profile = Assert.IsType<UserProfileResponse>(body?.Data);
        Assert.True(body!.Success);
        Assert.Equal("staff@example.com", profile.Email);
        Assert.DoesNotContain(
            profile.GetType().GetProperties(),
            property => property.Name.Contains("Password", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Register_InvalidRequest_ReturnsBadRequest()
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync(
            "/api/auth/register",
            new RegisterRequest("invalid-email", "123"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ApiResponse<object?>>();
        Assert.NotNull(body);
        Assert.False(body.Success);
        Assert.Null(body.Data);
        Assert.Contains(nameof(RegisterRequest.Email), body.Errors!.Keys);
        Assert.Contains(nameof(RegisterRequest.Password), body.Errors.Keys);
    }

    [Fact]
    public async Task Register_DuplicateNormalizedEmail_ReturnsConflict()
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateClient();
        await RegisterAsync(client, "staff@example.com");

        var response = await client.PostAsJsonAsync(
            "/api/auth/register",
            new RegisterRequest("  STAFF@EXAMPLE.COM  ", Password));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Login_ValidCredentials_ReturnsBearerToken()
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateClient();
        await RegisterAsync(client, "staff@example.com");

        var response = await client.PostAsJsonAsync(
            "/api/auth/login",
            new LoginRequest("  STAFF@EXAMPLE.COM  ", Password));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ApiResponse<AuthTokenResponse>>();
        var token = Assert.IsType<AuthTokenResponse>(body?.Data);
        Assert.True(body!.Success);
        Assert.Equal("Bearer", token.TokenType);
        Assert.False(string.IsNullOrWhiteSpace(token.AccessToken));
        Assert.True(token.ExpiresAtUtc > DateTimeOffset.UtcNow);
    }

    [Fact]
    public async Task Login_InvalidCredentials_ReturnsUnauthorized()
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateClient();
        await RegisterAsync(client, "staff@example.com");

        var response = await client.PostAsJsonAsync(
            "/api/auth/login",
            new LoginRequest("staff@example.com", "WrongPassword123!"));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ApiResponse<object?>>();
        Assert.NotNull(body);
        Assert.False(body.Success);
        Assert.Equal("Email or password is invalid.", body.Message);
    }

    [Fact]
    public async Task Profile_WithoutToken_ReturnsUnauthorized()
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/api/auth/profile");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("Bearer", response.Headers.WwwAuthenticate.Single().Scheme);
        var body = await response.Content.ReadFromJsonAsync<ApiResponse<object?>>();
        Assert.NotNull(body);
        Assert.False(body.Success);
        Assert.Null(body.Data);
        Assert.Equal(
            "Authentication is required or the access token is invalid.",
            body.Message);
    }

    [Fact]
    public async Task RegisterAndLogin_AnonymousEndpoints_DoNotRequireBearerToken()
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateClient();

        var registerResponse = await client.PostAsJsonAsync(
            "/api/auth/register",
            new RegisterRequest("anonymous@example.com", Password));
        var loginResponse = await client.PostAsJsonAsync(
            "/api/auth/login",
            new LoginRequest("anonymous@example.com", Password));

        Assert.Equal(HttpStatusCode.Created, registerResponse.StatusCode);
        Assert.Equal(HttpStatusCode.OK, loginResponse.StatusCode);
    }

    [Fact]
    public async Task Profile_TokenWithWrongSignature_ReturnsUnauthorized()
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            CreateToken(
                Guid.NewGuid(),
                DateTimeOffset.UtcNow.AddMinutes(30),
                "different-test-signing-key-with-at-least-32-bytes"));

        var response = await client.GetAsync("/api/auth/profile");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ApiResponse<object?>>();
        Assert.NotNull(body);
        Assert.False(body.Success);
        Assert.Null(body.Data);
    }

    [Theory]
    [InlineData("Different.Issuer", Audience)]
    [InlineData(Issuer, "Different.Audience")]
    public async Task Profile_TokenWithWrongIssuerOrAudience_ReturnsUnauthorized(
        string issuer,
        string audience)
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            CreateToken(
                Guid.NewGuid(),
                DateTimeOffset.UtcNow.AddMinutes(30),
                SigningKey,
                issuer,
                audience));

        var response = await client.GetAsync("/api/auth/profile");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ApiResponse<object?>>();
        Assert.NotNull(body);
        Assert.False(body.Success);
        Assert.Null(body.Data);
    }

    [Fact]
    public async Task Profile_ExpiredToken_ReturnsUnauthorized()
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            CreateToken(Guid.NewGuid(), DateTimeOffset.UtcNow.AddMinutes(-1), SigningKey));

        var response = await client.GetAsync("/api/auth/profile");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Profile_ValidToken_ReturnsAuthenticatedUser()
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateClient();
        var registeredUser = await RegisterAsync(client, "staff@example.com");
        var token = await LoginAsync(client, "staff@example.com");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            token.TokenType,
            token.AccessToken);

        var response = await client.GetAsync("/api/auth/profile");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ApiResponse<UserProfileResponse>>();
        var profile = Assert.IsType<UserProfileResponse>(body?.Data);
        Assert.Equal(registeredUser.Id, profile.Id);
        Assert.Equal(registeredUser.Email, profile.Email);
    }

    [Fact]
    public async Task Profile_UserDeactivatedAfterTokenIssued_ReturnsUnauthorized()
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateClient();
        var registeredUser = await RegisterAsync(client, "staff@example.com");
        var token = await LoginAsync(client, "staff@example.com");
        await factory.DeactivateUserAsync(registeredUser.Id);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            token.TokenType,
            token.AccessToken);

        var response = await client.GetAsync("/api/auth/profile");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Profile_TokenWithoutUserIdentifier_ReturnsUnauthorized()
    {
        await using var factory = new MiniErpApiFactory();
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            CreateToken(
                userId: null,
                DateTimeOffset.UtcNow.AddMinutes(30),
                SigningKey));

        var response = await client.GetAsync("/api/auth/profile");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private static async Task<UserProfileResponse> RegisterAsync(
        HttpClient client,
        string email)
    {
        var response = await client.PostAsJsonAsync(
            "/api/auth/register",
            new RegisterRequest(email, Password));
        response.EnsureSuccessStatusCode();

        var body = await response.Content.ReadFromJsonAsync<ApiResponse<UserProfileResponse>>();
        return Assert.IsType<UserProfileResponse>(body?.Data);
    }

    private static async Task<AuthTokenResponse> LoginAsync(
        HttpClient client,
        string email)
    {
        var response = await client.PostAsJsonAsync(
            "/api/auth/login",
            new LoginRequest(email, Password));
        response.EnsureSuccessStatusCode();

        var body = await response.Content.ReadFromJsonAsync<ApiResponse<AuthTokenResponse>>();
        return Assert.IsType<AuthTokenResponse>(body?.Data);
    }

    private static string CreateToken(
        Guid? userId,
        DateTimeOffset expiresAtUtc,
        string signingKey,
        string issuer = Issuer,
        string audience = Audience)
    {
        var issuedAtUtc = expiresAtUtc.AddMinutes(-30);
        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Email, "staff@example.com"),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString())
        };

        if (userId.HasValue)
        {
            claims.Add(new Claim(ClaimTypes.NameIdentifier, userId.Value.ToString()));
        }

        var token = new JwtSecurityToken(
            issuer: issuer,
            audience: audience,
            claims: claims,
            notBefore: issuedAtUtc.UtcDateTime,
            expires: expiresAtUtc.UtcDateTime,
            signingCredentials: new SigningCredentials(
                new SymmetricSecurityKey(Encoding.UTF8.GetBytes(signingKey)),
                SecurityAlgorithms.HmacSha256));

        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}
