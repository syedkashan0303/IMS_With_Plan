using IMS.Core.Constants;
using IMS.Core.Domain.Security;
using IMS.Core.Interfaces;
using IMS.Service.Security;
using IMS.Web.Infrastructure.Menu;

namespace IMS.Tests;

public class MenuServiceTests
{
    [Theory]
    [InlineData("/Masters/Items", "Masters", "Items")]
    [InlineData("/Masters/RawMaterials", "Masters", "Raw Materials")]
    [InlineData("/Purchase/Payments", "Purchase", "Supplier Payments")]
    [InlineData("/Purchase/PaymentDetails/12", "Purchase", "Supplier Payments")]
    [InlineData("/Purchase/PaymentAddInstallment/12", "Purchase", "Supplier Payments")]
    [InlineData("/Purchase/SupplierLedger", "Purchase", "Supplier Ledger")]
    [InlineData("/Purchase/Orders", "Purchase", "Purchase Orders")]
    [InlineData("/Purchase/OrderCreate", "Purchase", "Purchase Orders")]
    [InlineData("/Purchase/OrderDetails/5", "Purchase", "Purchase Orders")]
    [InlineData("/Purchase/Receipts", "Purchase", "Goods Receipts")]
    [InlineData("/Purchase/ReceiptDetails/9", "Purchase", "Goods Receipts")]
    [InlineData("/Purchase/OrderReceive/5", "Purchase", "Goods Receipts")]
    [InlineData("/Sales/Orders", "Sales", "Sales Orders")]
    [InlineData("/Sales/OrderCreate", "Sales", "Sales Orders")]
    [InlineData("/Sales/OrderEdit/5", "Sales", "Sales Orders")]
    [InlineData("/Sales/OrderDetails/5", "Sales", "Sales Orders")]
    [InlineData("/Sales/OrderPrint/5", "Sales", "Sales Orders")]
    [InlineData("/Sales/PaymentDetails/3", "Sales", "Customer Payments")]
    [InlineData("/Inventory/StockOnHand", "Inventory", "Stock on Hand")]
    [InlineData("/Inventory/OpeningStock", "Inventory", "Stock on Hand")]
    [InlineData("/Inventory/StockLedger", "Inventory", "Stock Ledger")]
    [InlineData("/Inventory/Transfers", "Inventory", "Stock Transfers")]
    [InlineData("/Inventory/TransferCreate", "Inventory", "Stock Transfers")]
    [InlineData("/Inventory/TransferDetails/4", "Inventory", "Stock Transfers")]
    [InlineData("/Inventory/Adjustments", "Inventory", "Stock Adjustments")]
    [InlineData("/Inventory/LowStock", "Inventory", "Low Stock")]
    [InlineData("/Reports", "Reports", "All Reports")]
    [InlineData("/Reports/Profit", "Reports", "Cost & Profit")]
    public async Task Detail_and_subpages_keep_matching_sidebar_parent_open_and_child_active(
        string path,
        string expectedParent,
        string expectedChild)
    {
        var service = new MenuService(new AllPermissionsStub(), new AuthenticatedWorkContextStub());

        var menu = await service.GetMenuAsync(path);

        var openParents = menu.Where(m => m.IsOpen).ToList();
        var parent = Assert.Single(openParents);
        Assert.Equal(expectedParent, parent.Title);

        var activeChildren = parent.Children.Where(c => c.IsActive).ToList();
        var child = Assert.Single(activeChildren);
        Assert.Equal(expectedChild, child.Title);
    }

    private sealed class AllPermissionsStub : IPermissionService
    {
        public Task<IReadOnlyList<Permission>> GetAllAsync() =>
            Task.FromResult<IReadOnlyList<Permission>>(Array.Empty<Permission>());

        public Task<IReadOnlyList<PermissionGroup>> GetGroupsAsync() =>
            Task.FromResult<IReadOnlyList<PermissionGroup>>(Array.Empty<PermissionGroup>());

        public Task<IReadOnlyList<string>> GetRolePermissionsAsync(int roleId) =>
            Task.FromResult<IReadOnlyList<string>>(Array.Empty<string>());

        public Task<IReadOnlyList<string>> GetUserPermissionsAsync(int userId) =>
            Task.FromResult<IReadOnlyList<string>>(PermissionNames.All.Select(p => p.Name).ToList());

        public Task<bool> AuthorizeAsync(int userId, string permissionName) => Task.FromResult(true);

        public Task UpdateRolePermissionsAsync(int roleId, IEnumerable<string> permissionNames) =>
            Task.CompletedTask;

        public void InvalidateCache() { }
    }

    private sealed class AuthenticatedWorkContextStub : IWorkContext
    {
        public int? UserId => 1;
        public string? UserName => "admin";
        public string? IpAddress => null;
        public string? UserAgent => null;
        public bool IsAuthenticated => true;
    }
}
