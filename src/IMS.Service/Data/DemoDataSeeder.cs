using IMS.Core.Constants;
using IMS.Core.Domain.Masters;
using IMS.Core.Domain.Users;
using IMS.Core.Enums;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace IMS.Service.Data;

/// <summary>
/// Seeds realistic demo master data so every screen has believable rows: warehouses, item
/// categories, items with their unit conversions, suppliers, customers and demo users.
/// Idempotent: rows are matched by their business key (name / code / e-mail) and only missing
/// rows are inserted, so it is safe to run on every application start.
/// </summary>
public class DemoDataSeeder
{
    private const string DemoPassword = "Demo@12345";

    private sealed record WarehouseSeed(string Name, WarehouseType Type);

    private sealed record CategorySeed(string Name, string? ParentName);

    private sealed record ConversionSeed(string UomName, decimal FactorToBase);

    private sealed record ItemSeed(
        string Code,
        string Name,
        ItemType Type,
        string CategoryName,
        string BaseUom,
        string? PurchaseUom,
        string? SalesUom,
        string? Size,
        string? Color,
        string? Material,
        int? Holes,
        decimal ReorderLevel,
        decimal ReorderQty,
        decimal StandardCost,
        decimal SalePrice,
        ConversionSeed[] Conversions);

    private sealed record SupplierSeed(
        string Code,
        string Name,
        string Phone,
        string Email,
        string Address,
        string TaxNo,
        int PaymentTermsDays,
        decimal OpeningBalance);

    private sealed record CustomerSeed(
        string Code,
        string Name,
        string Phone,
        string Email,
        string Address,
        string TaxNo,
        int PaymentTermsDays,
        decimal CreditLimit,
        decimal OpeningBalance);

    private sealed record UserSeed(
        string Email,
        string UserName,
        string FirstName,
        string LastName,
        string Phone,
        string Role);

    private static readonly WarehouseSeed[] WarehouseSeeds =
    {
        new("Raw Material Store - Unit 1", WarehouseType.RawMaterialStore),
        new("WIP Store - Moulding", WarehouseType.Wip),
        new("Finished Goods Store", WarehouseType.FinishedGoods),
        new("Scrap & Reject Store", WarehouseType.Scrap)
    };

    private static readonly CategorySeed[] CategorySeeds =
    {
        new("Buttons", null),
        new("Raw Material", null),
        new("Packaging", null),
        new("Plastic Buttons", "Buttons"),
        new("Polyester Buttons", "Buttons"),
        new("Metal Buttons", "Buttons"),
        new("Resin & Chemicals", "Raw Material"),
        new("Thread & Filament", "Raw Material"),
        new("Cartons", "Packaging"),
        new("Poly Bags & Labels", "Packaging")
    };

    private static readonly ConversionSeed[] ButtonConversions =
    {
        new("Dozen", 12m),
        new("Gross", 144m)
    };

    private static readonly ItemSeed[] ItemSeeds =
    {
        // Finished plastic buttons: kept in Pcs, bought and sold by the Gross.
        new("BTN-PL-18L-WHT", "Plastic Button 18L 2-Hole White", ItemType.Finished, "Plastic Buttons",
            "Pcs", "Gross", "Gross", "18L", "White", "Plastic", 2, 20000m, 50000m, 0.42m, 0.65m, ButtonConversions),
        new("BTN-PL-18L-BLK", "Plastic Button 18L 2-Hole Black", ItemType.Finished, "Plastic Buttons",
            "Pcs", "Gross", "Gross", "18L", "Black", "Plastic", 2, 20000m, 50000m, 0.42m, 0.65m, ButtonConversions),
        new("BTN-PL-20L-WHT", "Plastic Button 20L 2-Hole White", ItemType.Finished, "Plastic Buttons",
            "Pcs", "Gross", "Gross", "20L", "White", "Plastic", 2, 20000m, 50000m, 0.48m, 0.72m, ButtonConversions),
        new("BTN-PL-20L-NVY", "Plastic Button 20L 2-Hole Navy", ItemType.Finished, "Plastic Buttons",
            "Pcs", "Gross", "Gross", "20L", "Navy", "Plastic", 2, 15000m, 40000m, 0.48m, 0.72m, ButtonConversions),
        new("BTN-PL-24L-WHT", "Plastic Button 24L 4-Hole White", ItemType.Finished, "Plastic Buttons",
            "Pcs", "Gross", "Gross", "24L", "White", "Plastic", 4, 25000m, 60000m, 0.55m, 0.85m, ButtonConversions),
        new("BTN-PL-24L-BLK", "Plastic Button 24L 4-Hole Black", ItemType.Finished, "Plastic Buttons",
            "Pcs", "Gross", "Gross", "24L", "Black", "Plastic", 4, 25000m, 60000m, 0.55m, 0.85m, ButtonConversions),
        new("BTN-PL-28L-BEI", "Plastic Button 28L 4-Hole Beige", ItemType.Finished, "Plastic Buttons",
            "Pcs", "Gross", "Gross", "28L", "Beige", "Plastic", 4, 12000m, 30000m, 0.62m, 0.95m, ButtonConversions),

        // Polyester buttons (same sizing, higher cost).
        new("BTN-PE-16L-IVY", "Polyester Button 16L 4-Hole Ivory", ItemType.Finished, "Polyester Buttons",
            "Pcs", "Gross", "Gross", "16L", "Ivory", "Polyester", 4, 10000m, 25000m, 0.95m, 1.40m, ButtonConversions),
        new("BTN-PE-20L-GRY", "Polyester Button 20L 4-Hole Grey", ItemType.Finished, "Polyester Buttons",
            "Pcs", "Gross", "Gross", "20L", "Grey", "Polyester", 4, 10000m, 25000m, 1.05m, 1.55m, ButtonConversions),
        new("BTN-PE-24L-BRN", "Polyester Button 24L 4-Hole Brown", ItemType.Finished, "Polyester Buttons",
            "Pcs", "Gross", "Gross", "24L", "Brown", "Polyester", 4, 8000m, 20000m, 1.15m, 1.70m, ButtonConversions),
        new("BTN-PE-28L-BLK", "Polyester Button 28L 4-Hole Black", ItemType.Finished, "Polyester Buttons",
            "Pcs", "Gross", "Gross", "28L", "Black", "Polyester", 4, 8000m, 20000m, 1.25m, 1.85m, ButtonConversions),

        // Metal buttons: smaller volumes, bought by the Dozen or Gross.
        new("BTN-MT-20L-SLV", "Metal Button 20L 4-Hole Silver", ItemType.Finished, "Metal Buttons",
            "Pcs", "Gross", "Gross", "20L", "Silver", "Metal", 4, 5000m, 12000m, 3.20m, 4.75m, ButtonConversions),
        new("BTN-MT-24L-GLD", "Metal Button 24L 4-Hole Gold", ItemType.Finished, "Metal Buttons",
            "Pcs", "Gross", "Gross", "24L", "Gold", "Metal", 4, 4000m, 10000m, 3.60m, 5.20m, ButtonConversions),
        new("BTN-MT-27L-ANT", "Metal Button 27L 4-Hole Antique Brass", ItemType.Finished, "Metal Buttons",
            "Pcs", "Gross", "Gross", "27L", "Antique Brass", "Metal", 4, 3000m, 8000m, 4.10m, 5.90m, ButtonConversions),

        // Semi finished blanks that the moulding section produces for polishing.
        new("SF-BTN-18L-RAW", "Raw Button Blank 18L (Unpolished)", ItemType.SemiFinished, "Plastic Buttons",
            "Pcs", "Gross", null, "18L", "Natural", "Plastic", 2, 30000m, 75000m, 0.18m, 0m, ButtonConversions),
        new("SF-BTN-24L-RAW", "Raw Button Blank 24L (Unpolished)", ItemType.SemiFinished, "Plastic Buttons",
            "Pcs", "Gross", null, "24L", "Natural", "Plastic", 4, 30000m, 75000m, 0.22m, 0m, ButtonConversions),

        // Raw material: resin bought by the carton, issued in Kg.
        new("RM-RSN-ABS-NAT", "ABS Resin - Natural", ItemType.RawMaterial, "Resin & Chemicals",
            "Kg", "Carton", null, null, "Natural", "ABS", null, 500m, 1000m, 640m, 0m,
            new[] { new ConversionSeed("Carton", 25m) }),
        new("RM-RSN-PET-CLR", "Polyester Resin - Clear", ItemType.RawMaterial, "Resin & Chemicals",
            "Kg", "Carton", null, null, "Clear", "Polyester", null, 500m, 1000m, 585m, 0m,
            new[] { new ConversionSeed("Carton", 25m) }),
        new("RM-RSN-MEL-WHT", "Melamine Resin - White", ItemType.RawMaterial, "Resin & Chemicals",
            "Kg", "Carton", null, null, "White", "Melamine", null, 300m, 600m, 795m, 0m,
            new[] { new ConversionSeed("Carton", 20m) }),

        // Thread and filament: threads by the roll, filament by the Kg.
        new("RM-THR-POL-WHT", "Polyester Thread 5000 m - White", ItemType.RawMaterial, "Thread & Filament",
            "Roll", "Carton", null, null, "White", "Polyester", null, 40m, 60m, 950m, 0m,
            new[] { new ConversionSeed("Carton", 12m) }),
        new("RM-THR-POL-BLK", "Polyester Thread 5000 m - Black", ItemType.RawMaterial, "Thread & Filament",
            "Roll", "Carton", null, null, "Black", "Polyester", null, 40m, 60m, 950m, 0m,
            new[] { new ConversionSeed("Carton", 12m) }),
        new("RM-FIL-NYL-06", "Nylon Filament 0.6 mm", ItemType.RawMaterial, "Thread & Filament",
            "Kg", "Carton", null, null, "Natural", "Nylon", null, 150m, 300m, 1350m, 0m,
            new[] { new ConversionSeed("Carton", 10m) }),

        // Packaging: cartons, poly bags and labels.
        new("PK-CTN-SM", "Corrugated Carton 12x10x6 (Small)", ItemType.Packaging, "Cartons",
            "Pcs", "Carton", "Carton", null, null, "Corrugated board", null, 2000m, 5000m, 18.50m, 0m,
            new[] { new ConversionSeed("Carton", 100m) }),
        new("PK-CTN-LG", "Corrugated Carton 18x14x10 (Large)", ItemType.Packaging, "Cartons",
            "Pcs", "Carton", "Carton", null, null, "Corrugated board", null, 1000m, 3000m, 32m, 0m,
            new[] { new ConversionSeed("Carton", 50m) }),
        new("PK-BAG-PE-8X12", "Poly Bag 8x12 (1000 Pcs per pack)", ItemType.Packaging, "Poly Bags & Labels",
            "Pcs", "Box", "Box", null, null, "Polyethylene", null, 5000m, 10000m, 1.15m, 0m,
            new[] { new ConversionSeed("Box", 1000m) }),
        new("PK-LBL-4X6", "Shipping Label 4x6 (Roll of 500)", ItemType.Packaging, "Poly Bags & Labels",
            "Roll", "Carton", null, null, "White", "Paper", null, 24m, 48m, 420m, 0m,
            new[] { new ConversionSeed("Carton", 24m) }),

        // Consumable used by the moulding section.
        new("CN-CMP-MLD", "Mould Cleaning Compound", ItemType.Consumable, "Resin & Chemicals",
            "Kg", "Carton", null, null, "White", "Cleaning compound", null, 100m, 200m, 480m, 0m,
            new[] { new ConversionSeed("Carton", 20m) })
    };

    private static readonly SupplierSeed[] SupplierSeeds =
    {
        new("SUP-001", "Sindh Resin Trading Co.", "021-35671234", "sales@sindhresin.com.pk",
            "Plot 14, Sector 7-A, Korangi Industrial Area, Karachi", "1234567-8", 30, 485000m),
        new("SUP-002", "Faisalabad Polymer Supplies", "041-8721450", "accounts@faisalabadpolymer.pk",
            "21-A, Sargodha Road, Faisalabad", "2345678-1", 15, 218500m),
        new("SUP-003", "Al-Madina Thread Mills", "042-35771188", "orders@almadinathread.pk",
            "88, Ravi Road, Lahore", "3456789-2", 30, 96500m),
        new("SUP-004", "Packwell Industries", "021-32519900", "info@packwellind.com",
            "C-12, Bin Qasim Industrial Park, Karachi", "4567890-3", 45, 152000m),
        new("SUP-005", "Precision Moulds & Dies", "042-36660021", "precisionmoulds@gmail.com",
            "5-KM, Multan Road, Lahore", "5678901-4", 0, 0m),
        new("SUP-006", "Chenab Chemicals (Pvt) Ltd", "041-8813200", "finance@chenabchem.pk",
            "Plot 46, Value Addition City, Faisalabad", "6789012-5", 60, 312000m),
        new("SUP-007", "Royal Carton House", "021-34351122", "sales@royalcarton.pk",
            "D-77, S.I.T.E. Area, Karachi", "7890123-6", 15, 47800m),
        new("SUP-008", "Zamzam General Traders", "0300-8452210", "zamzam.traders@yahoo.com",
            "Shop 12, Bolton Market, Karachi", "8901234-7", 7, 0m)
    };

    private static readonly CustomerSeed[] CustomerSeeds =
    {
        new("CUS-001", "Rehman Textiles (Pvt) Ltd", "041-8730900", "purchase@rehmantextiles.pk",
            "3-A, Sargodha Road, Faisalabad", "9012345-8", 30, 500000m, 615000m),
        new("CUS-002", "Karachi Garments Co.", "021-35061200", "accounts@karachigarments.pk",
            "Plot 22, Korangi Creek Industrial Area, Karachi", "0123456-9", 15, 250000m, 187500m),
        new("CUS-003", "Crescent Apparel Mills", "042-35110044", "ap@crescentapparel.pk",
            "14-B, Ferozepur Road, Lahore", "1122334-5", 45, 750000m, 402000m),
        new("CUS-004", "Sialkot Sportswear (Pvt) Ltd", "052-3258800", "purchase@sialkotsportswear.pk",
            "9, Wazirabad Road, Sialkot", "2233445-6", 30, 300000m, 96000m),
        new("CUS-005", "North Star Knitwear", "021-36442211", "finance@northstarknitwear.pk",
            "B-5, F.B. Area, Block 16, Karachi", "3344556-7", 0, 0m, 0m),
        new("CUS-006", "Pak Denim Company", "042-37551166", "accounts@pakdenim.pk",
            "45, Sundar Industrial Estate, Lahore", "4455667-8", 60, 1000000m, 1284000m),
        new("CUS-007", "Lahore Fashion House", "042-36663355", "info@lahorefashionhouse.pk",
            "12, MM Alam Road, Gulberg III, Lahore", "5566778-9", 15, 150000m, 43250m),
        new("CUS-008", "Zenith Uniforms (Pvt) Ltd", "051-2851122", "purchase@zenithuniforms.pk",
            "Plot 8, I-9 Industrial Area, Islamabad", "6677889-0", 30, 400000m, 0m)
    };

    private static readonly UserSeed[] UserSeeds =
    {
        new("store.keeper@buttoncompany.local", "bilal.ahmed", "Bilal", "Ahmed", "0300-2214556", DefaultRoles.StoreKeeper),
        new("purchase.officer@buttoncompany.local", "usman.tariq", "Usman", "Tariq", "0321-7788990", DefaultRoles.PurchaseOfficer),
        new("sales.officer@buttoncompany.local", "ayesha.khan", "Ayesha", "Khan", "0333-4455667", DefaultRoles.SalesOfficer),
        new("production@buttoncompany.local", "faisal.iqbal", "Faisal", "Iqbal", "0345-1122334", DefaultRoles.ProductionSupervisor),
        new("accounts@buttoncompany.local", "sana.malik", "Sana", "Malik", "0301-9988776", DefaultRoles.Accountant)
    };

    private readonly AppDbContext _dbContext;
    private readonly UserManager<User> _userManager;
    private readonly RoleManager<Role> _roleManager;
    private readonly ILogger<DemoDataSeeder> _logger;

    public DemoDataSeeder(
        AppDbContext dbContext,
        UserManager<User> userManager,
        RoleManager<Role> roleManager,
        ILogger<DemoDataSeeder> logger)
    {
        _dbContext = dbContext;
        _userManager = userManager;
        _roleManager = roleManager;
        _logger = logger;
    }

    public async Task SeedAsync(CancellationToken cancellationToken = default)
    {
        await SeedWarehousesAsync(cancellationToken);
        await SeedCategoriesAsync(cancellationToken);
        await SeedItemsAsync(cancellationToken);
        await SeedSuppliersAsync(cancellationToken);
        await SeedCustomersAsync(cancellationToken);
        await SeedUsersAsync();
        await SeedCompanySettingsAsync(cancellationToken);
    }

    private async Task SeedWarehousesAsync(CancellationToken cancellationToken)
    {
        var existing = new HashSet<string>(
            await _dbContext.Warehouses.IgnoreQueryFilters().Select(w => w.Name).ToListAsync(cancellationToken),
            StringComparer.OrdinalIgnoreCase);

        var missing = WarehouseSeeds
            .Where(w => !existing.Contains(w.Name))
            .Select((w, index) => new Warehouse
            {
                Name = w.Name,
                Type = w.Type,
                CreatedAtUtc = DateTime.UtcNow.AddDays(-(180 - (index * 15)))
            })
            .ToList();

        if (missing.Count == 0)
        {
            return;
        }

        _dbContext.Warehouses.AddRange(missing);
        await _dbContext.SaveChangesAsync(cancellationToken);
        _logger.LogInformation("Demo data: {Count} warehouses added.", missing.Count);
    }

    private async Task SeedCategoriesAsync(CancellationToken cancellationToken)
    {
        var existing = new HashSet<string>(
            await _dbContext.ItemCategories.IgnoreQueryFilters().Select(c => c.Name).ToListAsync(cancellationToken),
            StringComparer.OrdinalIgnoreCase);

        // Roots first so the children can point at a persisted parent id.
        var roots = CategorySeeds
            .Where(c => c.ParentName is null && !existing.Contains(c.Name))
            .Select(c => new ItemCategory { Name = c.Name })
            .ToList();

        if (roots.Count > 0)
        {
            _dbContext.ItemCategories.AddRange(roots);
            await _dbContext.SaveChangesAsync(cancellationToken);

            foreach (var root in roots)
            {
                existing.Add(root.Name);
            }
        }

        var parentIds = (await _dbContext.ItemCategories
                .IgnoreQueryFilters()
                .Select(c => new { c.Id, c.Name })
                .ToListAsync(cancellationToken))
            .ToDictionary(c => c.Name, c => c.Id, StringComparer.OrdinalIgnoreCase);

        var children = CategorySeeds
            .Where(c => c.ParentName is not null
                        && !existing.Contains(c.Name)
                        && parentIds.ContainsKey(c.ParentName))
            .Select(c => new ItemCategory { Name = c.Name, ParentId = parentIds[c.ParentName!] })
            .ToList();

        if (children.Count == 0)
        {
            return;
        }

        _dbContext.ItemCategories.AddRange(children);
        await _dbContext.SaveChangesAsync(cancellationToken);
        _logger.LogInformation("Demo data: {Count} item categories added.", roots.Count + children.Count);
    }

    private async Task SeedItemsAsync(CancellationToken cancellationToken)
    {
        var existingCodes = new HashSet<string>(
            await _dbContext.Items.IgnoreQueryFilters().Select(i => i.Code).ToListAsync(cancellationToken),
            StringComparer.OrdinalIgnoreCase);

        var missing = ItemSeeds.Where(i => !existingCodes.Contains(i.Code)).ToList();
        if (missing.Count == 0)
        {
            return;
        }

        var uomIds = (await _dbContext.UnitsOfMeasure
                .IgnoreQueryFilters()
                .Select(u => new { u.Id, u.Name })
                .ToListAsync(cancellationToken))
            .ToDictionary(u => u.Name, u => u.Id, StringComparer.OrdinalIgnoreCase);

        var categoryIds = (await _dbContext.ItemCategories
                .IgnoreQueryFilters()
                .Select(c => new { c.Id, c.Name })
                .ToListAsync(cancellationToken))
            .ToDictionary(c => c.Name, c => c.Id, StringComparer.OrdinalIgnoreCase);

        var now = DateTime.UtcNow;
        var skipped = 0;

        for (var index = 0; index < missing.Count; index++)
        {
            var seed = missing[index];

            if (!uomIds.TryGetValue(seed.BaseUom, out var baseUomId))
            {
                skipped++;
                _logger.LogWarning(
                    "Demo data: unit of measure '{Unit}' is missing, item '{Code}' was skipped.",
                    seed.BaseUom, seed.Code);
                continue;
            }

            var item = new Item
            {
                Code = seed.Code,
                Name = seed.Name,
                ItemType = seed.Type,
                CategoryId = categoryIds.TryGetValue(seed.CategoryName, out var categoryId) ? categoryId : null,
                BaseUomId = baseUomId,
                PurchaseUomId = ResolveUom(uomIds, seed.PurchaseUom),
                SalesUomId = ResolveUom(uomIds, seed.SalesUom),
                Size = seed.Size,
                Color = seed.Color,
                Material = seed.Material,
                Holes = seed.Holes,
                ReorderLevel = seed.ReorderLevel,
                ReorderQty = seed.ReorderQty,
                StandardCost = seed.StandardCost,
                SalePrice = seed.SalePrice,
                IsActive = true,
                CreatedAtUtc = now.AddDays(-(170 - (index * 5)))
            };

            item.UomConversions.Add(new ItemUom { UomId = baseUomId, FactorToBase = 1m });

            foreach (var conversion in seed.Conversions)
            {
                if (conversion.UomName.Equals(seed.BaseUom, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (!uomIds.TryGetValue(conversion.UomName, out var conversionUomId))
                {
                    _logger.LogWarning(
                        "Demo data: unit of measure '{Unit}' is missing, conversion for item '{Code}' was skipped.",
                        conversion.UomName, seed.Code);
                    continue;
                }

                item.UomConversions.Add(new ItemUom
                {
                    UomId = conversionUomId,
                    FactorToBase = conversion.FactorToBase
                });
            }

            _dbContext.Items.Add(item);
        }

        if (_dbContext.ChangeTracker.HasChanges())
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        _logger.LogInformation(
            "Demo data: {Count} items added ({Skipped} skipped).",
            missing.Count - skipped, skipped);
    }

    private static int? ResolveUom(IReadOnlyDictionary<string, int> uomIds, string? name) =>
        name is not null && uomIds.TryGetValue(name, out var id) ? id : null;

    private async Task SeedSuppliersAsync(CancellationToken cancellationToken)
    {
        var existing = new HashSet<string>(
            await _dbContext.Suppliers.IgnoreQueryFilters().Select(s => s.Code).ToListAsync(cancellationToken),
            StringComparer.OrdinalIgnoreCase);

        var missing = SupplierSeeds
            .Where(s => !existing.Contains(s.Code))
            .Select((s, index) => new Supplier
            {
                Code = s.Code,
                Name = s.Name,
                Phone = s.Phone,
                Email = s.Email,
                Address = s.Address,
                TaxNo = s.TaxNo,
                PaymentTermsDays = s.PaymentTermsDays,
                OpeningBalance = s.OpeningBalance,
                IsActive = true,
                CreatedAtUtc = DateTime.UtcNow.AddDays(-(150 - (index * 8)))
            })
            .ToList();

        if (missing.Count == 0)
        {
            return;
        }

        _dbContext.Suppliers.AddRange(missing);
        await _dbContext.SaveChangesAsync(cancellationToken);
        _logger.LogInformation("Demo data: {Count} suppliers added.", missing.Count);
    }

    private async Task SeedCustomersAsync(CancellationToken cancellationToken)
    {
        var existing = new HashSet<string>(
            await _dbContext.Customers.IgnoreQueryFilters().Select(c => c.Code).ToListAsync(cancellationToken),
            StringComparer.OrdinalIgnoreCase);

        var missing = CustomerSeeds
            .Where(c => !existing.Contains(c.Code))
            .Select((c, index) => new Customer
            {
                Code = c.Code,
                Name = c.Name,
                Phone = c.Phone,
                Email = c.Email,
                Address = c.Address,
                TaxNo = c.TaxNo,
                PaymentTermsDays = c.PaymentTermsDays,
                CreditLimit = c.CreditLimit,
                OpeningBalance = c.OpeningBalance,
                IsActive = true,
                CreatedAtUtc = DateTime.UtcNow.AddDays(-(140 - (index * 8)))
            })
            .ToList();

        if (missing.Count == 0)
        {
            return;
        }

        _dbContext.Customers.AddRange(missing);
        await _dbContext.SaveChangesAsync(cancellationToken);
        _logger.LogInformation("Demo data: {Count} customers added.", missing.Count);
    }

    private async Task SeedUsersAsync()
    {
        foreach (var seed in UserSeeds)
        {
            if (await _userManager.FindByEmailAsync(seed.Email) is not null)
            {
                continue;
            }

            var user = new User
            {
                UserName = seed.UserName,
                Email = seed.Email,
                EmailConfirmed = true,
                PhoneNumber = seed.Phone,
                FirstName = seed.FirstName,
                LastName = seed.LastName,
                IsActive = true,
                MustChangePassword = false
            };

            var result = await _userManager.CreateAsync(user, DemoPassword);

            if (!result.Succeeded)
            {
                _logger.LogWarning(
                    "Demo data: user '{Email}' could not be created: {Errors}",
                    seed.Email, string.Join(" ", result.Errors.Select(e => e.Description)));
                continue;
            }

            if (await _roleManager.FindByNameAsync(seed.Role) is null)
            {
                _logger.LogWarning(
                    "Demo data: role '{Role}' is missing, user '{Email}' has no role.",
                    seed.Role, seed.Email);
                continue;
            }

            await _userManager.AddToRoleAsync(user, seed.Role);
            _logger.LogInformation("Demo data: user '{Email}' created with role '{Role}'.", seed.Email, seed.Role);
        }
    }

    private async Task SeedCompanySettingsAsync(CancellationToken cancellationToken)
    {
        var settings = await _dbContext.Settings
            .Where(s => s.Name == SettingNames.CompanyAddress
                        || s.Name == SettingNames.CompanyPhone
                        || s.Name == SettingNames.LowStockEmail)
            .ToListAsync(cancellationToken);

        var changed = false;

        foreach (var setting in settings.Where(s => string.IsNullOrWhiteSpace(s.Value)))
        {
            setting.Value = setting.Name switch
            {
                SettingNames.CompanyAddress =>
                    "Plot 14, Sector 7-A, Korangi Industrial Area, Karachi 74900, Pakistan",
                SettingNames.CompanyPhone => "021-35678900",
                SettingNames.LowStockEmail => "store@buttoncompany.local",
                _ => setting.Value
            };

            changed = true;
        }

        if (changed)
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
            _logger.LogInformation("Demo data: company contact settings filled in.");
        }
    }
}
