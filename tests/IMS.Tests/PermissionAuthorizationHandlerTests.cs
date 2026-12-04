using System.Security.Claims;
using IMS.Core.Constants;
using IMS.Core.Domain.Security;
using IMS.Core.Interfaces;
using IMS.Service.Security;
using IMS.Web.Authorization;
using Microsoft.AspNetCore.Authorization;

namespace IMS.Tests;

public class PermissionAuthorizationHandlerTests
{
    private const int UserId = 42;

    [Fact]
    public async Task HandleAsync_Succeeds_WhenUserHasPermission()
    {
        var context = CreateContext(isAuthenticated: true, workContextUserId: UserId);

        await CreateHandler(allowed: true, workContextUserId: UserId).HandleAsync(context);

        Assert.True(context.HasSucceeded);
    }

    [Fact]
    public async Task HandleAsync_DoesNotSucceed_WhenPermissionIsMissing()
    {
        var context = CreateContext(isAuthenticated: true, workContextUserId: UserId);

        await CreateHandler(allowed: false, workContextUserId: UserId).HandleAsync(context);

        Assert.False(context.HasSucceeded);
    }

    [Fact]
    public async Task HandleAsync_DoesNotSucceed_ForAnonymousUser()
    {
        var identity = new ClaimsIdentity();
        var user = new ClaimsPrincipal(identity);
        var context = new AuthorizationHandlerContext(
            new[] { new PermissionRequirement(PermissionNames.UsersManage) },
            user,
            resource: null);

        await CreateHandler(allowed: true, workContextUserId: UserId).HandleAsync(context);

        Assert.False(context.HasSucceeded);
    }

    [Fact]
    public async Task HandleAsync_DoesNotSucceed_WithoutWorkContextUser()
    {
        var context = CreateContext(isAuthenticated: true, workContextUserId: null);

        await CreateHandler(allowed: true, workContextUserId: null).HandleAsync(context);

        Assert.False(context.HasSucceeded);
    }

    private static AuthorizationHandlerContext CreateContext(bool isAuthenticated, int? workContextUserId)
    {
        var identity = new ClaimsIdentity(
            new[] { new Claim(ClaimTypes.NameIdentifier, UserId.ToString()) },
            isAuthenticated ? "Test" : null);

        return new AuthorizationHandlerContext(
            new[] { new PermissionRequirement(PermissionNames.UsersManage) },
            new ClaimsPrincipal(identity),
            resource: null);
    }

    private static IAuthorizationHandler CreateHandler(bool allowed, int? workContextUserId) =>
        new PermissionAuthorizationHandler(
            new StubPermissionService(allowed),
            new StubWorkContext { UserId = workContextUserId });

    private sealed class StubWorkContext : IWorkContext
    {
        public int? UserId { get; init; }

        public string? UserName => "tester";

        public string? IpAddress => "127.0.0.1";

        public string? UserAgent => "xunit";

        public bool IsAuthenticated => UserId.HasValue;
    }

    private sealed class StubPermissionService : IPermissionService
    {
        private readonly bool _allowed;

        public StubPermissionService(bool allowed) => _allowed = allowed;

        public Task<bool> AuthorizeAsync(int userId, string permissionName) => Task.FromResult(_allowed);

        public Task<IReadOnlyList<Permission>> GetAllAsync() => throw new NotSupportedException();

        public Task<IReadOnlyList<PermissionGroup>> GetGroupsAsync() => throw new NotSupportedException();

        public Task<IReadOnlyList<string>> GetRolePermissionsAsync(int roleId) => throw new NotSupportedException();

        public Task<IReadOnlyList<string>> GetUserPermissionsAsync(int userId) => throw new NotSupportedException();

        public Task UpdateRolePermissionsAsync(int roleId, IEnumerable<string> permissionNames) =>
            throw new NotSupportedException();

        public void InvalidateCache()
        {
        }
    }
}
