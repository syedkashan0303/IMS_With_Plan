using IMS.Core.Constants;
using IMS.Core.Enums;
using IMS.Core.Exceptions;
using IMS.Service.Masters;
using IMS.Web.Authorization;
using IMS.Web.Infrastructure;
using IMS.Web.Models;
using IMS.Web.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace IMS.Web.Controllers;

/// <summary>
/// Master data: items with their unit conversions, units of measure, categories and warehouses.
/// Suppliers and customers arrive with the next deliverable (D4).
/// </summary>
[Authorize]
public class MastersController : Controller
{
    private readonly IItemService _itemService;
    private readonly IUomService _uomService;
    private readonly IItemCategoryService _categoryService;
    private readonly IWarehouseService _warehouseService;

    public MastersController(
        IItemService itemService,
        IUomService uomService,
        IItemCategoryService categoryService,
        IWarehouseService warehouseService)
    {
        _itemService = itemService;
        _uomService = uomService;
        _categoryService = categoryService;
        _warehouseService = warehouseService;
    }

    // ----------------------------------------------------------------- items

    [HttpGet]
    [HasPermission(PermissionNames.MastersView)]
    public async Task<IActionResult> Items()
    {
        var categories = await _categoryService.GetAllAsync();

        SetHeader("Items", "Items");

        return View(new ItemListViewModel
        {
            Filter = new FilterBarModel
            {
                Placeholder = "Search item code or name...",
                ClearUrl = Url.Action(nameof(Items)),
                Selects = new[]
                {
                    new FilterSelect(
                        "ims-filter-category",
                        "Category",
                        "categoryId",
                        categories.Select(c => new FilterOption(c.Id.ToString(), c.Name)).ToArray()),
                    new FilterSelect(
                        "ims-filter-type",
                        "Type",
                        "itemType",
                        Enum.GetValues<ItemType>()
                            .Select(t => new FilterOption(t.ToString(), t.ToDisplayName()))
                            .ToArray()),
                    new FilterSelect(
                        "ims-filter-status",
                        "Status",
                        "isActive",
                        new[] { new FilterOption("true", "Active"), new FilterOption("false", "Inactive") })
                }
            }
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ItemList()
    {
        var request = DataTableRequest.FromRequest(Request);

        var page = await _itemService.SearchAsync(new ItemSearchQuery
        {
            Search = string.IsNullOrWhiteSpace(request.SearchValue) ? null : request.SearchValue,
            CategoryId = int.TryParse(Request.Form["categoryId"], out var categoryId) ? categoryId : null,
            ItemType = Request.Form["itemType"].ToString(),
            IsActive = bool.TryParse(Request.Form["isActive"], out var isActive) ? isActive : null,
            PageIndex = request.PageIndex,
            PageSize = request.PageSize,
            SortColumn = request.SortColumn,
            SortDirection = request.SortDirection
        });

        return Json(DataTableResponse<ItemListItem>.Create(request.Draw, page.TotalCount, page.ToList()));
    }

    [HttpGet]
    [HasPermission(PermissionNames.MastersManage)]
    public async Task<IActionResult> ItemCreate()
    {
        SetHeader("New item", "Items", Url.Action(nameof(Items)), "New item");

        return View(await BuildItemModelAsync(new ItemSaveViewModel()));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [HasPermission(PermissionNames.MastersManage)]
    public async Task<IActionResult> ItemCreate(ItemSaveViewModel model)
    {
        if (!ModelState.IsValid)
        {
            SetHeader("New item", "Items", Url.Action(nameof(Items)), "New item");
            return View(await BuildItemModelAsync(model));
        }

        try
        {
            await _itemService.CreateAsync(ToSaveRequest(model));
            TempData.ToastSuccess($"The item '{model.Code}' was created.");
            return RedirectToAction(nameof(Items));
        }
        catch (BusinessException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            SetHeader("New item", "Items", Url.Action(nameof(Items)), "New item");
            return View(await BuildItemModelAsync(model));
        }
    }

    [HttpGet]
    [HasPermission(PermissionNames.MastersManage)]
    public async Task<IActionResult> ItemEdit(int id)
    {
        var data = await _itemService.GetForEditAsync(id);
        if (data is null)
        {
            return NotFound();
        }

        SetHeader("Edit item", "Items", Url.Action(nameof(Items)), "Edit item");

        var model = new ItemSaveViewModel
        {
            Id = data.Item.Id,
            Code = data.Item.Code,
            Name = data.Item.Name,
            ItemType = data.Item.ItemType,
            CategoryId = data.Item.CategoryId,
            BaseUomId = data.Item.BaseUomId,
            PurchaseUomId = data.Item.PurchaseUomId,
            SalesUomId = data.Item.SalesUomId,
            Size = data.Item.Size,
            Color = data.Item.Color,
            Material = data.Item.Material,
            Holes = data.Item.Holes,
            ReorderLevel = data.Item.ReorderLevel,
            ReorderQty = data.Item.ReorderQty,
            StandardCost = data.Item.StandardCost,
            SalePrice = data.Item.SalePrice,
            IsActive = data.Item.IsActive,
            UomConversions = data.UomConversions
                .Select(c => new ItemUomRowViewModel { UomId = c.UomId, FactorToBase = c.FactorToBase })
                .ToList()
        };

        return View(await BuildItemModelAsync(model));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [HasPermission(PermissionNames.MastersManage)]
    public async Task<IActionResult> ItemEdit(ItemSaveViewModel model)
    {
        if (!ModelState.IsValid)
        {
            SetHeader("Edit item", "Items", Url.Action(nameof(Items)), "Edit item");
            return View(await BuildItemModelAsync(model));
        }

        try
        {
            await _itemService.UpdateAsync(model.Id, ToSaveRequest(model));
            TempData.ToastSuccess($"The item '{model.Code}' was saved.");
            return RedirectToAction(nameof(Items));
        }
        catch (BusinessException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            SetHeader("Edit item", "Items", Url.Action(nameof(Items)), "Edit item");
            return View(await BuildItemModelAsync(model));
        }
    }

    // ------------------------------------------------------- units of measure

    [HttpGet]
    [HasPermission(PermissionNames.MastersView)]
    public IActionResult Uoms()
    {
        SetHeader("Units of Measure", "Units of Measure");

        return View(new UomListViewModel
        {
            Filter = new FilterBarModel
            {
                Placeholder = "Search unit name...",
                ClearUrl = Url.Action(nameof(Uoms))
            }
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UomList()
    {
        var request = DataTableRequest.FromRequest(Request);

        var page = await _uomService.SearchAsync(new UomSearchQuery
        {
            Search = string.IsNullOrWhiteSpace(request.SearchValue) ? null : request.SearchValue,
            PageIndex = request.PageIndex,
            PageSize = request.PageSize,
            SortColumn = request.SortColumn,
            SortDirection = request.SortDirection
        });

        return Json(DataTableResponse<UomListItem>.Create(request.Draw, page.TotalCount, page.ToList()));
    }

    [HttpGet]
    [HasPermission(PermissionNames.MastersManage)]
    public IActionResult UomCreate()
    {
        SetHeader("New unit", "Units of Measure", Url.Action(nameof(Uoms)), "New unit");
        return View(new UomSaveViewModel());
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [HasPermission(PermissionNames.MastersManage)]
    public async Task<IActionResult> UomCreate(UomSaveViewModel model)
    {
        if (!ModelState.IsValid)
        {
            SetHeader("New unit", "Units of Measure", Url.Action(nameof(Uoms)), "New unit");
            return View(model);
        }

        try
        {
            await _uomService.CreateAsync(model.Name);
            TempData.ToastSuccess($"The unit '{model.Name}' was created.");
            return RedirectToAction(nameof(Uoms));
        }
        catch (BusinessException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            SetHeader("New unit", "Units of Measure", Url.Action(nameof(Uoms)), "New unit");
            return View(model);
        }
    }

    [HttpGet]
    [HasPermission(PermissionNames.MastersManage)]
    public async Task<IActionResult> UomEdit(int id)
    {
        var uom = await _uomService.GetByIdAsync(id);
        if (uom is null)
        {
            return NotFound();
        }

        SetHeader("Edit unit", "Units of Measure", Url.Action(nameof(Uoms)), "Edit unit");

        return View(new UomSaveViewModel { Id = uom.Id, Name = uom.Name });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [HasPermission(PermissionNames.MastersManage)]
    public async Task<IActionResult> UomEdit(UomSaveViewModel model)
    {
        if (!ModelState.IsValid)
        {
            SetHeader("Edit unit", "Units of Measure", Url.Action(nameof(Uoms)), "Edit unit");
            return View(model);
        }

        try
        {
            await _uomService.UpdateAsync(model.Id, model.Name);
            TempData.ToastSuccess($"The unit '{model.Name}' was saved.");
            return RedirectToAction(nameof(Uoms));
        }
        catch (BusinessException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            SetHeader("Edit unit", "Units of Measure", Url.Action(nameof(Uoms)), "Edit unit");
            return View(model);
        }
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [HasPermission(PermissionNames.MastersManage)]
    public async Task<IActionResult> UomDelete(int id)
    {
        try
        {
            await _uomService.DeleteAsync(id);
            TempData.ToastSuccess("The unit was deleted.");
        }
        catch (BusinessException exception)
        {
            TempData.ToastError(exception.Message);
        }

        return RedirectToAction(nameof(Uoms));
    }

    // ------------------------------------------------------------- categories

    [HttpGet]
    [HasPermission(PermissionNames.MastersView)]
    public IActionResult Categories()
    {
        SetHeader("Item Categories", "Item Categories");

        return View(new CategoryListViewModel
        {
            Filter = new FilterBarModel
            {
                Placeholder = "Search category or parent...",
                ClearUrl = Url.Action(nameof(Categories))
            }
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CategoryList()
    {
        var request = DataTableRequest.FromRequest(Request);

        var page = await _categoryService.SearchAsync(new CategorySearchQuery
        {
            Search = string.IsNullOrWhiteSpace(request.SearchValue) ? null : request.SearchValue,
            PageIndex = request.PageIndex,
            PageSize = request.PageSize,
            SortColumn = request.SortColumn,
            SortDirection = request.SortDirection
        });

        return Json(DataTableResponse<CategoryListItem>.Create(request.Draw, page.TotalCount, page.ToList()));
    }

    [HttpGet]
    [HasPermission(PermissionNames.MastersManage)]
    public async Task<IActionResult> CategoryCreate()
    {
        SetHeader("New category", "Item Categories", Url.Action(nameof(Categories)), "New category");

        return View(new CategorySaveViewModel { AvailableCategories = await _categoryService.GetAllAsync() });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [HasPermission(PermissionNames.MastersManage)]
    public async Task<IActionResult> CategoryCreate(CategorySaveViewModel model)
    {
        if (!ModelState.IsValid)
        {
            model.AvailableCategories = await _categoryService.GetAllAsync();
            SetHeader("New category", "Item Categories", Url.Action(nameof(Categories)), "New category");
            return View(model);
        }

        try
        {
            await _categoryService.CreateAsync(model.Name, model.ParentId);
            TempData.ToastSuccess($"The category '{model.Name}' was created.");
            return RedirectToAction(nameof(Categories));
        }
        catch (BusinessException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            model.AvailableCategories = await _categoryService.GetAllAsync();
            SetHeader("New category", "Item Categories", Url.Action(nameof(Categories)), "New category");
            return View(model);
        }
    }

    [HttpGet]
    [HasPermission(PermissionNames.MastersManage)]
    public async Task<IActionResult> CategoryEdit(int id)
    {
        var category = await _categoryService.GetByIdAsync(id);
        if (category is null)
        {
            return NotFound();
        }

        SetHeader("Edit category", "Item Categories", Url.Action(nameof(Categories)), "Edit category");

        return View(new CategorySaveViewModel
        {
            Id = category.Id,
            Name = category.Name,
            ParentId = category.ParentId,
            AvailableCategories = await _categoryService.GetAllAsync()
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [HasPermission(PermissionNames.MastersManage)]
    public async Task<IActionResult> CategoryEdit(CategorySaveViewModel model)
    {
        if (!ModelState.IsValid)
        {
            model.AvailableCategories = await _categoryService.GetAllAsync();
            SetHeader("Edit category", "Item Categories", Url.Action(nameof(Categories)), "Edit category");
            return View(model);
        }

        try
        {
            await _categoryService.UpdateAsync(model.Id, model.Name, model.ParentId);
            TempData.ToastSuccess($"The category '{model.Name}' was saved.");
            return RedirectToAction(nameof(Categories));
        }
        catch (BusinessException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            model.AvailableCategories = await _categoryService.GetAllAsync();
            SetHeader("Edit category", "Item Categories", Url.Action(nameof(Categories)), "Edit category");
            return View(model);
        }
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [HasPermission(PermissionNames.MastersManage)]
    public async Task<IActionResult> CategoryDelete(int id)
    {
        try
        {
            await _categoryService.DeleteAsync(id);
            TempData.ToastSuccess("The category was deleted.");
        }
        catch (BusinessException exception)
        {
            TempData.ToastError(exception.Message);
        }

        return RedirectToAction(nameof(Categories));
    }

    // ------------------------------------------------------------- warehouses

    [HttpGet]
    [HasPermission(PermissionNames.MastersView)]
    public IActionResult Warehouses()
    {
        SetHeader("Warehouses", "Warehouses");

        return View(new WarehouseListViewModel
        {
            Filter = new FilterBarModel
            {
                Placeholder = "Search warehouse name...",
                ClearUrl = Url.Action(nameof(Warehouses)),
                Selects = new[]
                {
                    new FilterSelect(
                        "ims-filter-warehouse-type",
                        "Type",
                        "warehouseType",
                        Enum.GetValues<WarehouseType>()
                            .Select(t => new FilterOption(t.ToString(), t.ToDisplayName()))
                            .ToArray())
                }
            }
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> WarehouseList()
    {
        var request = DataTableRequest.FromRequest(Request);

        var page = await _warehouseService.SearchAsync(new WarehouseSearchQuery
        {
            Search = string.IsNullOrWhiteSpace(request.SearchValue) ? null : request.SearchValue,
            Type = Request.Form["warehouseType"].ToString(),
            PageIndex = request.PageIndex,
            PageSize = request.PageSize,
            SortColumn = request.SortColumn,
            SortDirection = request.SortDirection
        });

        return Json(DataTableResponse<WarehouseListItem>.Create(request.Draw, page.TotalCount, page.ToList()));
    }

    [HttpGet]
    [HasPermission(PermissionNames.MastersManage)]
    public IActionResult WarehouseCreate()
    {
        SetHeader("New warehouse", "Warehouses", Url.Action(nameof(Warehouses)), "New warehouse");
        return View(new WarehouseSaveViewModel());
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [HasPermission(PermissionNames.MastersManage)]
    public async Task<IActionResult> WarehouseCreate(WarehouseSaveViewModel model)
    {
        if (!ModelState.IsValid)
        {
            SetHeader("New warehouse", "Warehouses", Url.Action(nameof(Warehouses)), "New warehouse");
            return View(model);
        }

        try
        {
            await _warehouseService.CreateAsync(model.Name, model.Type);
            TempData.ToastSuccess($"The warehouse '{model.Name}' was created.");
            return RedirectToAction(nameof(Warehouses));
        }
        catch (BusinessException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            SetHeader("New warehouse", "Warehouses", Url.Action(nameof(Warehouses)), "New warehouse");
            return View(model);
        }
    }

    [HttpGet]
    [HasPermission(PermissionNames.MastersManage)]
    public async Task<IActionResult> WarehouseEdit(int id)
    {
        var warehouse = await _warehouseService.GetByIdAsync(id);
        if (warehouse is null)
        {
            return NotFound();
        }

        SetHeader("Edit warehouse", "Warehouses", Url.Action(nameof(Warehouses)), "Edit warehouse");

        return View(new WarehouseSaveViewModel
        {
            Id = warehouse.Id,
            Name = warehouse.Name,
            Type = warehouse.Type
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [HasPermission(PermissionNames.MastersManage)]
    public async Task<IActionResult> WarehouseEdit(WarehouseSaveViewModel model)
    {
        if (!ModelState.IsValid)
        {
            SetHeader("Edit warehouse", "Warehouses", Url.Action(nameof(Warehouses)), "Edit warehouse");
            return View(model);
        }

        try
        {
            await _warehouseService.UpdateAsync(model.Id, model.Name, model.Type);
            TempData.ToastSuccess($"The warehouse '{model.Name}' was saved.");
            return RedirectToAction(nameof(Warehouses));
        }
        catch (BusinessException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            SetHeader("Edit warehouse", "Warehouses", Url.Action(nameof(Warehouses)), "Edit warehouse");
            return View(model);
        }
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [HasPermission(PermissionNames.MastersManage)]
    public async Task<IActionResult> WarehouseDelete(int id)
    {
        try
        {
            await _warehouseService.DeleteAsync(id);
            TempData.ToastSuccess("The warehouse was deleted.");
        }
        catch (BusinessException exception)
        {
            TempData.ToastError(exception.Message);
        }

        return RedirectToAction(nameof(Warehouses));
    }

    // ------------------------------------- suppliers and customers (deliverable D4)

    [HttpGet]
    [HasPermission(PermissionNames.SuppliersManage)]
    public IActionResult Suppliers() =>
        Placeholder("Suppliers", PermissionNames.SuppliersManage);

    [HttpGet]
    [HasPermission(PermissionNames.CustomersManage)]
    public IActionResult Customers() =>
        Placeholder("Customers", PermissionNames.CustomersManage);

    private IActionResult Placeholder(string title, string permission)
    {
        SetHeader(title, title);
        return View("~/Views/Placeholder/ModulePage.cshtml", new PlaceholderViewModel(title, "Masters", permission));
    }

    /// <summary>
    /// Sets the page title and a <c>Home / Masters</c> breadcrumb. The optional <paramref name="tail"/>
    /// adds a final, non clickable crumb (used by the create/edit screens).
    /// </summary>
    private void SetHeader(string title, string page, string? pageUrl = null, string? tail = null)
    {
        ViewData["Title"] = title;

        var breadcrumbs = new List<BreadcrumbItem>
        {
            new("Home", "/"),
            new("Masters"),
            pageUrl is null ? new BreadcrumbItem(page) : new BreadcrumbItem(page, pageUrl)
        };

        if (!string.IsNullOrEmpty(tail))
        {
            breadcrumbs.Add(new BreadcrumbItem(tail));
        }

        ViewData["Breadcrumbs"] = breadcrumbs;
    }

    private async Task<ItemSaveViewModel> BuildItemModelAsync(ItemSaveViewModel model)
    {
        model.AvailableUoms = await _uomService.GetAllAsync();
        model.AvailableCategories = await _categoryService.GetAllAsync();
        return model;
    }

    private static ItemSaveRequest ToSaveRequest(ItemSaveViewModel model) => new()
    {
        Code = model.Code,
        Name = model.Name,
        ItemType = model.ItemType,
        CategoryId = model.CategoryId,
        BaseUomId = model.BaseUomId,
        PurchaseUomId = model.PurchaseUomId,
        SalesUomId = model.SalesUomId,
        Size = model.Size,
        Color = model.Color,
        Material = model.Material,
        Holes = model.Holes,
        ReorderLevel = model.ReorderLevel,
        ReorderQty = model.ReorderQty,
        StandardCost = model.StandardCost,
        SalePrice = model.SalePrice,
        IsActive = model.IsActive,
        UomConversions = model.UomConversions
            .Select(row => new ItemUomInput(row.UomId, row.FactorToBase))
            .ToList()
    };
}
