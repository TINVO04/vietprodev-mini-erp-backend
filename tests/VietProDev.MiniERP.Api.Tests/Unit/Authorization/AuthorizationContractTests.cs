using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using VietProDev.MiniERP.Api.Common.Authorization;

namespace VietProDev.MiniERP.Api.Tests;

public sealed class AuthorizationContractTests
{
    [Fact]
    public void SystemRoles_DefinesExactlyTheRequiredCanonicalRoles()
    {
        Assert.Equal(
            [
                SystemRoles.Admin,
                SystemRoles.Manager,
                SystemRoles.Staff,
                SystemRoles.Accountant
            ],
            SystemRoles.All);
        Assert.Equal(SystemRoles.All.Count, SystemRoles.All.Distinct().Count());
        Assert.All(SystemRoles.All, role => Assert.Equal(role.ToUpperInvariant(), role));
    }

    [Theory]
    [InlineData(AuthorizationPolicies.AdminOnly, SystemRoles.Admin, true)]
    [InlineData(AuthorizationPolicies.AdminOnly, SystemRoles.Manager, false)]
    [InlineData(AuthorizationPolicies.OrderCreate, SystemRoles.Staff, true)]
    [InlineData(AuthorizationPolicies.OrderCreate, SystemRoles.Accountant, false)]
    [InlineData(AuthorizationPolicies.OrderApprove, SystemRoles.Manager, true)]
    [InlineData(AuthorizationPolicies.OrderApprove, SystemRoles.Staff, false)]
    [InlineData(AuthorizationPolicies.InventoryRead, SystemRoles.Staff, true)]
    [InlineData(AuthorizationPolicies.InventoryRead, SystemRoles.Accountant, false)]
    [InlineData(AuthorizationPolicies.PaymentCreate, SystemRoles.Accountant, true)]
    [InlineData(AuthorizationPolicies.PaymentCreate, SystemRoles.Staff, false)]
    [InlineData(AuthorizationPolicies.ReportRead, SystemRoles.Manager, true)]
    [InlineData(AuthorizationPolicies.ReportRead, SystemRoles.Staff, false)]
    public async Task RegisteredPolicies_EnforceTheExpectedRoleMatrix(
        string policyName,
        string role,
        bool expectedAuthorized)
    {
        await using var factory = new Integration.MiniErpApiFactory();
        var authorizationPolicyProvider = factory.Services.GetRequiredService<IAuthorizationPolicyProvider>();
        var authorizationService = factory.Services.GetRequiredService<IAuthorizationService>();
        var policy = await authorizationPolicyProvider.GetPolicyAsync(policyName);
        var principal = CreatePrincipal(role);

        Assert.NotNull(policy);

        var result = await authorizationService.AuthorizeAsync(principal, null, policy!);

        Assert.Equal(expectedAuthorized, result.Succeeded);
    }

    private static ClaimsPrincipal CreatePrincipal(string role) =>
        new(new ClaimsIdentity(
            [
                new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()),
                new Claim(ClaimTypes.Role, role)
            ],
            authenticationType: "Test"));
}
