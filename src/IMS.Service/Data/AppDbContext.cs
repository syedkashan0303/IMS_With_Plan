using System.Linq.Expressions;
using System.Text.Json;
using IMS.Core.Domain.Auditing;
using IMS.Core.Domain.Common;
using IMS.Core.Domain.Configuration;
using IMS.Core.Domain.Inventory;
using IMS.Core.Domain.Masters;
using IMS.Core.Domain.Production;
using IMS.Core.Domain.Purchase;
using IMS.Core.Domain.Sales;
using IMS.Core.Domain.Security;
using IMS.Core.Domain.Users;
using IMS.Core.Enums;
using IMS.Core.Interfaces;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace IMS.Service.Data;

/// <summary>
/// EF Core context for the whole application. Writes the audit trail and stamps audit columns
/// on save; soft deleted entities are hidden by global query filters.
/// </summary>
public class AppDbContext : IdentityDbContext<User, Role, int>
{
    /// <summary>
    /// Properties that must not create audit noise (or must not leak into the audit trail).
    /// A modification touching only these properties is not logged.
    /// </summary>
    private static readonly HashSet<string> AuditIgnoredProperties = new(StringComparer.Ordinal)
    {
        nameof(IAuditable.UpdatedAtUtc),
        nameof(IAuditable.UpdatedByUserId),
        "LastLoginAtUtc",
        "PasswordChangedAtUtc",
        "PasswordHash",
        "SecurityStamp",
        "ConcurrencyStamp"
    };

    private static readonly JsonSerializerOptions AuditJsonOptions = new() { WriteIndented = false };

    private readonly IWorkContext _workContext;

    public AppDbContext(DbContextOptions<AppDbContext> options, IWorkContext workContext)
        : base(options)
    {
        _workContext = workContext;
    }

    public DbSet<Permission> Permissions => Set<Permission>();

    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();

    public DbSet<LoginHistory> LoginHistories => Set<LoginHistory>();

    public DbSet<Setting> Settings => Set<Setting>();

    public DbSet<Item> Items => Set<Item>();

    public DbSet<ItemUom> ItemUoms => Set<ItemUom>();

    public DbSet<UnitOfMeasure> UnitsOfMeasure => Set<UnitOfMeasure>();

    public DbSet<ItemCategory> ItemCategories => Set<ItemCategory>();

    public DbSet<Warehouse> Warehouses => Set<Warehouse>();

    public DbSet<Supplier> Suppliers => Set<Supplier>();

    public DbSet<Customer> Customers => Set<Customer>();

    public DbSet<StockMovement> StockMovements => Set<StockMovement>();

    public DbSet<StockBalance> StockBalances => Set<StockBalance>();

    public DbSet<StockAdjustment> StockAdjustments => Set<StockAdjustment>();

    public DbSet<StockAdjustmentLine> StockAdjustmentLines => Set<StockAdjustmentLine>();

    public DbSet<StockTransfer> StockTransfers => Set<StockTransfer>();

    public DbSet<StockTransferLine> StockTransferLines => Set<StockTransferLine>();

    public DbSet<DocumentSequence> DocumentSequences => Set<DocumentSequence>();

    public DbSet<PurchaseOrder> PurchaseOrders => Set<PurchaseOrder>();

    public DbSet<PurchaseOrderLine> PurchaseOrderLines => Set<PurchaseOrderLine>();

    public DbSet<GoodsReceipt> GoodsReceipts => Set<GoodsReceipt>();

    public DbSet<GoodsReceiptLine> GoodsReceiptLines => Set<GoodsReceiptLine>();

    public DbSet<ExpenseType> ExpenseTypes => Set<ExpenseType>();

    public DbSet<GoodsReceiptExpense> GoodsReceiptExpenses => Set<GoodsReceiptExpense>();

    public DbSet<SupplierPayment> SupplierPayments => Set<SupplierPayment>();

    public DbSet<PurchaseOrderPayment> PurchaseOrderPayments => Set<PurchaseOrderPayment>();

    public DbSet<SupplierPaymentAllocation> SupplierPaymentAllocations => Set<SupplierPaymentAllocation>();

    public DbSet<SalesOrder> SalesOrders => Set<SalesOrder>();

    public DbSet<SalesOrderLine> SalesOrderLines => Set<SalesOrderLine>();

    public DbSet<Delivery> Deliveries => Set<Delivery>();

    public DbSet<DeliveryLine> DeliveryLines => Set<DeliveryLine>();

    public DbSet<Invoice> Invoices => Set<Invoice>();

    public DbSet<InvoiceLine> InvoiceLines => Set<InvoiceLine>();

    public DbSet<CustomerPayment> CustomerPayments => Set<CustomerPayment>();

    public DbSet<CustomerPaymentAllocation> CustomerPaymentAllocations => Set<CustomerPaymentAllocation>();

    public DbSet<BillOfMaterials> BillOfMaterials => Set<BillOfMaterials>();

    public DbSet<BomLine> BomLines => Set<BomLine>();

    public DbSet<ProductionOrder> ProductionOrders => Set<ProductionOrder>();

    public DbSet<ProductionOrderMaterial> ProductionOrderMaterials => Set<ProductionOrderMaterial>();

    public override int SaveChanges()
    {
        ApplyAuditColumns();
        var (added, other) = PrepareAuditEntries();
        if (other.Count > 0)
        {
            AuditLogs.AddRange(other);
        }

        var result = base.SaveChanges();

        if (added.Count > 0)
        {
            CompleteAddedAudits(added);
            result += base.SaveChanges();
        }

        return result;
    }

    public override async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        ApplyAuditColumns();
        var (added, other) = PrepareAuditEntries();
        if (other.Count > 0)
        {
            AuditLogs.AddRange(other);
        }

        var result = await base.SaveChangesAsync(cancellationToken);

        if (added.Count > 0)
        {
            CompleteAddedAudits(added);
            result += await base.SaveChangesAsync(cancellationToken);
        }

        return result;
    }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        // Identity tables get friendlier names; the role claims table stores permissions.
        builder.Entity<User>().ToTable("Users");
        builder.Entity<Role>().ToTable("Roles");
        builder.Entity<IdentityUserRole<int>>().ToTable("UserRoles");
        builder.Entity<IdentityUserClaim<int>>().ToTable("UserClaims");
        builder.Entity<IdentityUserLogin<int>>().ToTable("UserLogins");
        builder.Entity<IdentityUserToken<int>>().ToTable("UserTokens");
        builder.Entity<IdentityRoleClaim<int>>().ToTable("RoleClaims");

        builder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);

        ApplySoftDeleteQueryFilters(builder);
    }

    private static void ApplySoftDeleteQueryFilters(ModelBuilder builder)
    {
        foreach (var entityType in builder.Model.GetEntityTypes())
        {
            if (!typeof(ISoftDelete).IsAssignableFrom(entityType.ClrType))
            {
                continue;
            }

            var parameter = Expression.Parameter(entityType.ClrType, "e");
            var property = Expression.Property(parameter, nameof(ISoftDelete.IsDeleted));
            var filter = Expression.Lambda(Expression.Not(property), parameter);
            builder.Entity(entityType.ClrType).HasQueryFilter(filter);
        }
    }

    private void ApplyAuditColumns()
    {
        var now = DateTime.UtcNow;
        var userId = _workContext.UserId;

        foreach (var entry in ChangeTracker.Entries<IAuditable>())
        {
            if (entry.State == EntityState.Added)
            {
                if (entry.Entity.CreatedAtUtc == default)
                {
                    entry.Entity.CreatedAtUtc = now;
                }

                entry.Entity.CreatedByUserId ??= userId;
            }
            else if (entry.State == EntityState.Modified)
            {
                entry.Entity.UpdatedAtUtc = now;
                entry.Entity.UpdatedByUserId = userId;
            }
        }
    }

    private (List<EntityEntry> Added, List<AuditLog> Other) PrepareAuditEntries()
    {
        var added = new List<EntityEntry>();
        var other = new List<AuditLog>();

        foreach (var entry in ChangeTracker.Entries())
        {
            if (entry.Entity is AuditLog or LoginHistory)
            {
                continue;
            }

            if (entry.State is not (EntityState.Added or EntityState.Modified or EntityState.Deleted))
            {
                continue;
            }

            if (entry.Metadata.IsOwned())
            {
                continue;
            }

            if (entry.State == EntityState.Added)
            {
                added.Add(entry);
                continue;
            }

            var auditLog = CreateAuditLog(entry, entry.State == EntityState.Modified ? AuditAction.Modified : AuditAction.Deleted);
            if (auditLog is not null)
            {
                other.Add(auditLog);
            }
        }

        return (added, other);
    }

    private void CompleteAddedAudits(List<EntityEntry> added)
    {
        foreach (var entry in added)
        {
            var auditLog = CreateAuditLog(entry, AuditAction.Added);
            if (auditLog is null)
            {
                continue;
            }

            auditLog.EntityId = GetKeyValues(entry);
            AuditLogs.Add(auditLog);
        }
    }

    private AuditLog? CreateAuditLog(EntityEntry entry, AuditAction action)
    {
        var now = DateTime.UtcNow;

        if (action == AuditAction.Modified)
        {
            var changed = entry.Properties
                .Where(p => p.IsModified && !AuditIgnoredProperties.Contains(p.Metadata.Name))
                .ToList();

            if (changed.Count == 0)
            {
                return null;
            }

            return NewLog(entry, action, SerializeValues(changed, useOriginalValues: true), SerializeValues(changed, useOriginalValues: false), now);
        }

        if (action == AuditAction.Deleted)
        {
            return NewLog(entry, action, SerializeValues(entry.Properties, useOriginalValues: true), null, now);
        }

        return NewLog(
            entry,
            action,
            null,
            SerializeValues(entry.Properties.Where(p => !AuditIgnoredProperties.Contains(p.Metadata.Name)), useOriginalValues: false),
            now);
    }

    private AuditLog NewLog(EntityEntry entry, AuditAction action, string? oldValues, string? newValues, DateTime now) => new()
    {
        UserId = _workContext.UserId,
        UserName = _workContext.UserName ?? "system",
        IpAddress = _workContext.IpAddress,
        Action = action,
        EntityName = entry.Metadata.ClrType.Name,
        EntityId = action == AuditAction.Added ? string.Empty : GetKeyValues(entry),
        OldValues = oldValues,
        NewValues = newValues,
        TimestampUtc = now,
        CreatedAtUtc = now,
        CreatedByUserId = _workContext.UserId
    };

    private static string? SerializeValues(IEnumerable<PropertyEntry> properties, bool useOriginalValues)
    {
        var values = new Dictionary<string, object?>();

        foreach (var property in properties)
        {
            if (property.Metadata.IsShadowProperty())
            {
                continue;
            }

            values[property.Metadata.Name] = useOriginalValues ? property.OriginalValue : property.CurrentValue;
        }

        return values.Count == 0 ? null : JsonSerializer.Serialize(values, AuditJsonOptions);
    }

    private static string GetKeyValues(EntityEntry entry)
    {
        var primaryKey = entry.Metadata.FindPrimaryKey();
        if (primaryKey is null)
        {
            return string.Empty;
        }

        return string.Join(
            ",",
            primaryKey.Properties.Select(p => entry.Property(p.Name).CurrentValue?.ToString() ?? string.Empty));
    }
}
