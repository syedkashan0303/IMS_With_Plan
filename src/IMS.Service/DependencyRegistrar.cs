using IMS.Core.Domain.Users;
using IMS.Core.Interfaces;
using IMS.Service.Configuration;
using IMS.Service.Dashboard;
using IMS.Service.Data;
using IMS.Service.Inventory;
using IMS.Service.Logging;
using IMS.Service.Masters;
using IMS.Service.Production;
using IMS.Service.Purchase;
using IMS.Service.Sales;
using IMS.Service.Security;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace IMS.Service;

/// <summary>
/// Registers the database, Identity, repositories and business services.
/// </summary>
public static class DependencyRegistrar
{
    public static IServiceCollection AddImsServices(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Default");

        if (string.IsNullOrWhiteSpace(connectionString))
        {
            // Keep the container functional; login/database calls will fail with a clear connection error.
            connectionString = "Host=localhost;Port=5432;Database=ims;Username=postgres";
        }

        services.AddDbContext<AppDbContext>(options =>
            options.UseNpgsql(connectionString, npgsql =>
                npgsql.MigrationsAssembly(typeof(AppDbContext).Assembly.FullName)));

        services.AddIdentity<User, Role>(options =>
            {
                options.Password.RequiredLength = 8;
                options.Password.RequireDigit = true;
                options.Password.RequireLowercase = true;
                options.Password.RequireUppercase = true;
                options.Password.RequireNonAlphanumeric = false;
                options.Password.RequiredUniqueChars = 1;

                options.Lockout.AllowedForNewUsers = true;
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);

                options.User.RequireUniqueEmail = true;
                options.SignIn.RequireConfirmedAccount = false;
            })
            .AddEntityFrameworkStores<AppDbContext>()
            .AddDefaultTokenProviders();

        services.AddMemoryCache();

        // The web layer replaces this with the real HttpContext based implementation.
        services.TryAddScoped<IWorkContext, NullWorkContext>();

        services.AddScoped(typeof(IRepository<>), typeof(EfRepository<>));

        services.AddScoped<IPermissionService, PermissionService>();
        services.AddScoped<IRoleService, RoleService>();
        services.AddScoped<IUserService, UserService>();
        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<IAuditService, AuditService>();
        services.AddScoped<ISettingService, SettingService>();
        services.AddScoped<IUomService, UomService>();
        services.AddScoped<IItemCategoryService, ItemCategoryService>();
        services.AddScoped<IWarehouseService, WarehouseService>();
        services.AddScoped<IItemService, ItemService>();
        services.AddScoped<ISupplierService, SupplierService>();
        services.AddScoped<ICustomerService, CustomerService>();
        services.AddScoped<IMasterImportService, MasterImportService>();
        services.AddScoped<IStockService, StockService>();
        services.AddScoped<IOpeningStockService, OpeningStockService>();
        services.AddScoped<IDocumentSequenceService, DocumentSequenceService>();
        services.AddScoped<IStockAdjustmentService, StockAdjustmentService>();
        services.AddScoped<IStockTransferService, StockTransferService>();
        services.AddScoped<IInventoryReportService, InventoryReportService>();
        services.AddScoped<IPurchaseOrderService, PurchaseOrderService>();
        services.AddScoped<IGoodsReceiptService, GoodsReceiptService>();
        services.AddScoped<IExpenseTypeService, ExpenseTypeService>();
        services.AddScoped<ISupplierPaymentService, SupplierPaymentService>();
        services.AddScoped<ISalesOrderService, SalesOrderService>();
        services.AddScoped<IDeliveryService, DeliveryService>();
        services.AddScoped<IInvoiceService, InvoiceService>();
        services.AddScoped<ICustomerPaymentService, CustomerPaymentService>();
        services.AddScoped<IBomService, BomService>();
        services.AddScoped<IProductionOrderService, ProductionOrderService>();
        services.AddScoped<IDashboardService, DashboardService>();

        services.AddScoped<DataSeeder>();
        services.AddScoped<DemoDataSeeder>();
        services.Configure<SeedAdminOptions>(configuration.GetSection(SeedAdminOptions.SectionName));

        return services;
    }
}
