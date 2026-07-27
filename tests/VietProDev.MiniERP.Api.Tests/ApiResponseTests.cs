using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using VietProDev.MiniERP.Api.Common.Responses;

namespace VietProDev.MiniERP.Api.Tests;

public sealed class ApiResponseTests
{
    [Fact]
    public void SuccessResult_PreservesTypedDataAndHasNoErrors()
    {
        var response = ApiResponse<int>.SuccessResult(42);

        Assert.True(response.Success);
        Assert.Equal("Success", response.Message);
        Assert.Equal(42, response.Data);
        Assert.Null(response.Errors);
    }

    [Fact]
    public void FailureResult_ForValueType_HasNullData()
    {
        var response = ApiResponse.FailureResult("Request failed.");

        Assert.False(response.Success);
        Assert.Equal("Request failed.", response.Message);
        Assert.Null(response.Data);
        Assert.Null(response.Errors);
    }

    [Fact]
    public void FailureResult_AcceptsTypedValidationErrors()
    {
        IReadOnlyDictionary<string, string[]> errors =
            new Dictionary<string, string[]>
            {
                ["Quantity"] = ["Quantity must be greater than zero."]
            };

        var response = ApiResponse.FailureResult(
            "One or more validation errors occurred.",
            errors);

        Assert.False(response.Success);
        Assert.Null(response.Data);
        Assert.Same(errors, response.Errors);
    }

    [Fact]
    public void AddAuthorization_RegistersAuthorizationOptions()
    {
        var services = new ServiceCollection();

        services.AddAuthorization();

        using var provider = services.BuildServiceProvider();

        Assert.NotNull(provider.GetService<IOptions<AuthorizationOptions>>());
    }
}
