using System.ComponentModel.DataAnnotations;
using IMS.Core.Domain.Masters;
using IMS.Core.Enums;
using IMS.Service.Masters;
using IMS.Web.Models;

namespace IMS.Web.ViewModels;

public sealed class ItemListViewModel
{
    public bool IsRawMaterials { get; init; }

    public FilterBarModel Filter { get; init; } = new();
}

public sealed class ItemUomRowViewModel
{
    public int UomId { get; set; }

    [Range(typeof(decimal), "0.0001", "100000000",
        ErrorMessage = "The conversion factor must be between 0.0001 and 100,000,000.")]
    public decimal FactorToBase { get; set; } = 1m;
}

public sealed class ItemSaveViewModel
{
    public int Id { get; set; }

    public bool IsEdit => Id > 0;

    [Required(ErrorMessage = "Item code is required.")]
    [StringLength(50, ErrorMessage = "The item code cannot exceed 50 characters.")]
    [Display(Name = "Item code")]
    public string Code { get; set; } = string.Empty;

    [Required(ErrorMessage = "Item name is required.")]
    [StringLength(200, ErrorMessage = "The item name cannot exceed 200 characters.")]
    [Display(Name = "Item name")]
    public string Name { get; set; } = string.Empty;

    [Display(Name = "Item type")]
    public ItemType ItemType { get; set; } = ItemType.Finished;

    [Display(Name = "Category")]
    public int? CategoryId { get; set; }

    [Range(1, int.MaxValue, ErrorMessage = "Select the base unit of measure.")]
    [Display(Name = "Base unit (stock)")]
    public int BaseUomId { get; set; }

    [Display(Name = "Purchase unit")]
    public int? PurchaseUomId { get; set; }

    [Display(Name = "Sales unit")]
    public int? SalesUomId { get; set; }

    [StringLength(50, ErrorMessage = "The size cannot exceed 50 characters.")]
    [Display(Name = "Size (ligne)")]
    public string? Size { get; set; }

    [StringLength(50, ErrorMessage = "The colour cannot exceed 50 characters.")]
    [Display(Name = "Colour")]
    public string? Color { get; set; }

    [StringLength(100, ErrorMessage = "The material cannot exceed 100 characters.")]
    [Display(Name = "Material")]
    public string? Material { get; set; }

    [Range(0, 1000000, ErrorMessage = "The number of holes cannot be more than 1,000,000.")]
    [Display(Name = "Holes")]
    public int? Holes { get; set; }

    [Range(typeof(decimal), "0", "1000000", ErrorMessage = "The reorder level cannot be negative or more than 1,000,000.")]
    [Display(Name = "Reorder level")]
    public decimal ReorderLevel { get; set; }

    [Range(typeof(decimal), "0", "1000000", ErrorMessage = "The reorder quantity cannot be negative or more than 1,000,000.")]
    [Display(Name = "Reorder quantity")]
    public decimal ReorderQty { get; set; }

    [Range(typeof(decimal), "0", "100000000", ErrorMessage = "The standard cost cannot be negative or more than 100,000,000.")]
    [Display(Name = "Standard cost")]
    public decimal StandardCost { get; set; }

    [Range(typeof(decimal), "0", "100000000", ErrorMessage = "The sale price cannot be negative or more than 100,000,000.")]
    [Display(Name = "Sale price")]
    public decimal SalePrice { get; set; }

    [Display(Name = "Active")]
    public bool IsActive { get; set; } = true;

    public List<ItemUomRowViewModel> UomConversions { get; set; } = new();

    public IReadOnlyList<UnitOfMeasure> AvailableUoms { get; set; } = Array.Empty<UnitOfMeasure>();

    public IReadOnlyList<ItemCategory> AvailableCategories { get; set; } = Array.Empty<ItemCategory>();
}

public sealed class UomListViewModel
{
    public FilterBarModel Filter { get; init; } = new();
}

public sealed class UomSaveViewModel
{
    public int Id { get; set; }

    [Required(ErrorMessage = "Unit name is required.")]
    [StringLength(50, ErrorMessage = "The unit name cannot exceed 50 characters.")]
    [Display(Name = "Unit name")]
    public string Name { get; set; } = string.Empty;
}

public sealed class CategoryListViewModel
{
    public FilterBarModel Filter { get; init; } = new();
}

public sealed class CategorySaveViewModel
{
    public int Id { get; set; }

    [Required(ErrorMessage = "Category name is required.")]
    [StringLength(100, ErrorMessage = "The category name cannot exceed 100 characters.")]
    [Display(Name = "Category name")]
    public string Name { get; set; } = string.Empty;

    [Display(Name = "Parent category")]
    public int? ParentId { get; set; }

    public IReadOnlyList<ItemCategory> AvailableCategories { get; set; } = Array.Empty<ItemCategory>();
}

public sealed class WarehouseListViewModel
{
    public FilterBarModel Filter { get; init; } = new();
}

public sealed class SupplierListViewModel
{
    public FilterBarModel Filter { get; init; } = new();
}

public sealed class SupplierSaveViewModel
{
    public int Id { get; set; }

    public bool IsEdit => Id > 0;

    [Required(ErrorMessage = "Supplier code is required.")]
    [StringLength(50, ErrorMessage = "The supplier code cannot exceed 50 characters.")]
    [Display(Name = "Supplier code")]
    public string Code { get; set; } = string.Empty;

    [Required(ErrorMessage = "Supplier name is required.")]
    [StringLength(200, ErrorMessage = "The supplier name cannot exceed 200 characters.")]
    [Display(Name = "Supplier name")]
    public string Name { get; set; } = string.Empty;

    [StringLength(30, ErrorMessage = "The phone number cannot exceed 30 characters.")]
    [Display(Name = "Phone")]
    public string? Phone { get; set; }

    [StringLength(200, ErrorMessage = "The email address cannot exceed 200 characters.")]
    [Display(Name = "Email")]
    public string? Email { get; set; }

    [StringLength(500, ErrorMessage = "The address cannot exceed 500 characters.")]
    [Display(Name = "Address")]
    public string? Address { get; set; }

    [StringLength(50, ErrorMessage = "The tax number cannot exceed 50 characters.")]
    [Display(Name = "NTN / GST")]
    public string? TaxNo { get; set; }

    [Range(0, 365, ErrorMessage = "Payment terms must be between 0 and 365 days.")]
    [Display(Name = "Payment terms (days)")]
    public int PaymentTermsDays { get; set; }

    [StringLength(80)]
    [Display(Name = "Country")]
    public string Country { get; set; } = "Pakistan";

    [StringLength(10)]
    [Display(Name = "Default currency")]
    public string CurrencyCode { get; set; } = "PKR";

    [Range(typeof(decimal), "0", "1000000000", ErrorMessage = "The opening balance cannot be negative or more than 1,000,000,000.")]
    [Display(Name = "Opening balance")]
    public decimal OpeningBalance { get; set; }

    [Display(Name = "Active")]
    public bool IsActive { get; set; } = true;
}

public sealed class CustomerListViewModel
{
    public FilterBarModel Filter { get; init; } = new();
}

public sealed class CustomerSaveViewModel
{
    public int Id { get; set; }

    public bool IsEdit => Id > 0;

    [Required(ErrorMessage = "Customer code is required.")]
    [StringLength(50, ErrorMessage = "The customer code cannot exceed 50 characters.")]
    [Display(Name = "Customer code")]
    public string Code { get; set; } = string.Empty;

    [Required(ErrorMessage = "Customer name is required.")]
    [StringLength(200, ErrorMessage = "The customer name cannot exceed 200 characters.")]
    [Display(Name = "Customer name")]
    public string Name { get; set; } = string.Empty;

    [StringLength(30, ErrorMessage = "The phone number cannot exceed 30 characters.")]
    [Display(Name = "Phone")]
    public string? Phone { get; set; }

    [StringLength(200, ErrorMessage = "The email address cannot exceed 200 characters.")]
    [Display(Name = "Email")]
    public string? Email { get; set; }

    [StringLength(500, ErrorMessage = "The address cannot exceed 500 characters.")]
    [Display(Name = "Address")]
    public string? Address { get; set; }

    [StringLength(50, ErrorMessage = "The tax number cannot exceed 50 characters.")]
    [Display(Name = "NTN / GST")]
    public string? TaxNo { get; set; }

    [Range(0, 365, ErrorMessage = "Payment terms must be between 0 and 365 days.")]
    [Display(Name = "Payment terms (days)")]
    public int PaymentTermsDays { get; set; }

    [StringLength(80)]
    [Display(Name = "Country")]
    public string Country { get; set; } = "Pakistan";

    [StringLength(10)]
    [Display(Name = "Default currency")]
    public string CurrencyCode { get; set; } = "PKR";

    [Range(typeof(decimal), "0", "1000000000", ErrorMessage = "The credit limit cannot be negative or more than 1,000,000,000.")]
    [Display(Name = "Credit limit")]
    public decimal CreditLimit { get; set; }

    [Range(typeof(decimal), "0", "1000000000", ErrorMessage = "The opening balance cannot be negative or more than 1,000,000,000.")]
    [Display(Name = "Opening balance")]
    public decimal OpeningBalance { get; set; }

    [Display(Name = "Active")]
    public bool IsActive { get; set; } = true;
}

public sealed class ImportViewModel
{
    [Display(Name = "What to import")]
    public ImportType Type { get; set; } = ImportType.Items;

    [Display(Name = "Excel file (.xlsx)")]
    public IFormFile? File { get; set; }

    public int ImportedCount { get; set; }

    public IReadOnlyList<ImportRowError> Errors { get; set; } = Array.Empty<ImportRowError>();
}

public sealed class WarehouseSaveViewModel
{
    public int Id { get; set; }

    [Required(ErrorMessage = "Warehouse name is required.")]
    [StringLength(100, ErrorMessage = "The warehouse name cannot exceed 100 characters.")]
    [Display(Name = "Warehouse name")]
    public string Name { get; set; } = string.Empty;

    [Display(Name = "Warehouse type")]
    public WarehouseType Type { get; set; } = WarehouseType.RawMaterialStore;
}
