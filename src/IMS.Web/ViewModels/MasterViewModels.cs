using System.ComponentModel.DataAnnotations;
using IMS.Core.Domain.Masters;
using IMS.Core.Enums;
using IMS.Web.Models;

namespace IMS.Web.ViewModels;

public sealed class ItemListViewModel
{
    public FilterBarModel Filter { get; init; } = new();
}

public sealed class ItemUomRowViewModel
{
    public int UomId { get; set; }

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

    [Display(Name = "Holes")]
    public int? Holes { get; set; }

    [Display(Name = "Reorder level")]
    public decimal ReorderLevel { get; set; }

    [Display(Name = "Reorder quantity")]
    public decimal ReorderQty { get; set; }

    [Display(Name = "Standard cost")]
    public decimal StandardCost { get; set; }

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
