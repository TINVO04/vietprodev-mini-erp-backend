using VietProDev.MiniERP.Api.Features.Auth.Dtos;
using VietProDev.MiniERP.Api.Features.Auth.Validators;

namespace VietProDev.MiniERP.Api.Tests;

public sealed class AuthValidationTests
{
    [Fact]
    public async Task Register_ValidRequest_IsValid()
    {
        var validator = new RegisterRequestValidator();
        var request = new RegisterRequest("staff@example.com", "StrongPassword123!");

        var result = await validator.ValidateAsync(request);

        Assert.True(result.IsValid);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not-an-email")]
    public async Task Register_InvalidEmail_IsInvalid(string email)
    {
        var validator = new RegisterRequestValidator();
        var request = new RegisterRequest(email, "StrongPassword123!");

        var result = await validator.ValidateAsync(request);

        Assert.Contains(result.Errors, error => error.PropertyName == nameof(request.Email));
    }

    [Fact]
    public async Task Register_EmailExceedsMaximumLength_IsInvalid()
    {
        var validator = new RegisterRequestValidator();
        var request = new RegisterRequest(
            $"{new string('a', 244)}@example.com",
            "StrongPassword123!");

        var result = await validator.ValidateAsync(request);

        Assert.Contains(result.Errors, error => error.PropertyName == nameof(request.Email));
    }

    [Theory]
    [InlineData("")]
    [InlineData("12345")]
    public async Task Register_PasswordShorterThanSixCharacters_IsInvalid(string password)
    {
        var validator = new RegisterRequestValidator();
        var request = new RegisterRequest("staff@example.com", password);

        var result = await validator.ValidateAsync(request);

        Assert.Contains(result.Errors, error => error.PropertyName == nameof(request.Password));
    }

    [Fact]
    public async Task Register_PasswordExceedsMaximumLength_IsInvalid()
    {
        var validator = new RegisterRequestValidator();
        var request = new RegisterRequest("staff@example.com", new string('p', 129));

        var result = await validator.ValidateAsync(request);

        Assert.Contains(result.Errors, error => error.PropertyName == nameof(request.Password));
    }

    [Fact]
    public async Task Login_ValidRequest_IsValid()
    {
        var validator = new LoginRequestValidator();
        var request = new LoginRequest("staff@example.com", "StrongPassword123!");

        var result = await validator.ValidateAsync(request);

        Assert.True(result.IsValid);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not-an-email")]
    public async Task Login_InvalidEmail_IsInvalid(string email)
    {
        var validator = new LoginRequestValidator();
        var request = new LoginRequest(email, "StrongPassword123!");

        var result = await validator.ValidateAsync(request);

        Assert.Contains(result.Errors, error => error.PropertyName == nameof(request.Email));
    }

    [Theory]
    [InlineData("")]
    public async Task Login_EmptyPassword_IsInvalid(string password)
    {
        var validator = new LoginRequestValidator();
        var request = new LoginRequest("staff@example.com", password);

        var result = await validator.ValidateAsync(request);

        Assert.Contains(result.Errors, error => error.PropertyName == nameof(request.Password));
    }

    [Fact]
    public async Task Login_PasswordExceedsMaximumLength_IsInvalid()
    {
        var validator = new LoginRequestValidator();
        var request = new LoginRequest("staff@example.com", new string('p', 129));

        var result = await validator.ValidateAsync(request);

        Assert.Contains(result.Errors, error => error.PropertyName == nameof(request.Password));
    }
}
