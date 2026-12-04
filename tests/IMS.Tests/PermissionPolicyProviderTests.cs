using IMS.Core.Constants;
using IMS.Web.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;

namespace IMS.Tests;

public class PermissionPolicyProviderTests
{
    private static PermissionPolicyProvider CreateProvider() =>
        new(Options.Create(new AuthorizationOptions()));

    [Fact]
    public async Task GetPolicyAsync_BuildsPolicyForPermissionRequirement()
    {
        var provider = CreateProvider();

        var policy = await provider.GetPolicyAsync(
            PermissionPolicyProvider.PolicyPrefix + PermissionNames.UsersManage);

        Assert.NotNull(policy);
        var requirement = Assert.Single(policy!.Requirements.OfType<PermissionRequirement>());
        Assert.Equal(PermissionNames.UsersManage, requirement.Permission);
        Assert.Contains(policy.Requirements, r => r is not PermissionRequirement);
    }

    [Fact]
    public void HasPermissionAttribute_UsesPermissionPolicyName()
    {
        var attribute = new HasPermissionAttribute(PermissionNames.AuditView);

        Assert.Equal(PermissionNames.AuditView, attribute.Permission);
        Assert.Equal("permission:Audit.View", attribute.Policy);
    }

    [Fact]
    public async Task GetPolicyAsync_UnknownPolicyFallsBackToDefaultProvider()
    {
        var provider = CreateProvider();

        var policy = await provider.GetPolicyAsync("SomeOtherPolicy");

        Assert.Null(policy);
    }
}
