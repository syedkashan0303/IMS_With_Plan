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
/// Master data: items with their unit conversions, units of measure, categories, warehouses,
/// suppliers and customers, plus the Excel import of items, suppliers and customers.
/// </summary>
[Authorize]
public class MastersController : Controller
{
    private readonly IItemService _itemService;
    private readonly IUomService _uomService;
    private readonly IItemCategoryService _categoryService;
    private readonly IWarehouseService _warehouseService;
    private readonly ISupplierService _supplierService;
    private readonly ICustomerService _customerService;
    private readonly IMasterImportService _importService;

    public MastersController(
        IItemService itemService,
        IUomService uomService,
        IItemCategoryService categoryService,
        IWarehouseService warehouseService,
        ISupplierService supplierService,
        ICustomerService customerService,
        IMasterImportService importService)
    {
        _itemService = itemService;
        _uomService = uomService;
        _categoryService = categoryService;
        _warehouseService = warehouseService;
        _supplierService = supplierService;
        _customerService = customerService;
        _importService = importService;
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
            IsRawMaterials = false,
            Filter = new FilterBarModel
            {
                Placeholder = "Search selling product code or name...",
                ClearUrl = Url.Action(nameof(Items)),
                Selects = new[]
                {
                    new FilterSelect(
                        "ims-filter-category",
                        "Category",
                        "categoryId",
                        categories.Select(c => new FilterOption(c.Id.ToString(), c.Name)).ToArray()),
                    new FilterSelect(
                        "ims-filter-status",
                        "Status",
                        "isActive",
                        new[] { new FilterOption("true", "Active"), new FilterOption("false", "Inactive") })
                }
            }
        });
    }

    [HttpGet]
    [HasPermission(PermissionNames.MastersView)]
    public async Task<IActionResult> RawMaterials()
    {
        var categories = await _categoryService.GetAllAsync();

        SetHeader("Raw Materials", "Raw Materials");

        return View("Items", new ItemListViewModel
        {
            IsRawMaterials = true,
            Filter = new FilterBarModel
            {
                Placeholder = "Search raw material code or name...",
                ClearUrl = Url.Action(nameof(RawMaterials)),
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
                            .Where(t => t != ItemType.Finished)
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
        var scope = Request.Form["scope"].ToString();
        bool? onlyFinished = string.Equals(scope, "raw", StringComparison.OrdinalIgnoreCase)
            ? false
            : string.Equals(scope, "finished", StringComparison.OrdinalIgnoreCase)
                ? true
                : null;

        var page = await _itemService.SearchAsync(new ItemSearchQuery
        {
            Search = string.IsNullOrWhiteSpace(request.SearchValue) ? null : request.SearchValue,
            CategoryId = int.TryParse(Request.Form["categoryId"], out var categoryId) ? categoryId : null,
            ItemType = Request.Form["itemType"].ToString(),
            OnlyFinished = onlyFinished,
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
    public async Task<IActionResult> ItemCreate(ItemType? type = null)
    {
        var itemType = type ?? ItemType.Finished;
        SetItemFormHeader(itemType, isEdit: false);

        return View(await BuildItemModelAsync(new ItemSaveViewModel { ItemType = itemType }));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [HasPermission(PermissionNames.MastersManage)]
    public async Task<IActionResult> ItemCreate(ItemSaveViewModel model)
    {
        if (!ModelState.IsValid)
        {
            SetItemFormHeader(model.ItemType, isEdit: false);
            return View(await BuildItemModelAsync(model));
        }

        try
        {
            await _itemService.CreateAsync(ToSaveRequest(model));
            TempData.ToastSuccess($"The item '{model.Code}' was created.");
            return RedirectToAction(model.ItemType == ItemType.Finished ? nameof(Items) : nameof(RawMaterials));
        }
        catch (BusinessException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            SetItemFormHeader(model.ItemType, isEdit: false);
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

        SetItemFormHeader(data.Item.ItemType, isEdit: true);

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
            SetItemFormHeader(model.ItemType, isEdit: true);
            return View(await BuildItemModelAsync(model));
        }

        try
        {
            await _itemService.UpdateAsync(model.Id, ToSaveRequest(model));
            TempData.ToastSuccess($"The item '{model.Code}' was saved.");
            return RedirectToAction(model.ItemType == ItemType.Finished ? nameof(Items) : nameof(RawMaterials));
        }
        catch (BusinessException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            SetItemFormHeader(model.ItemType, isEdit: true);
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

    // ----------------------------------------------------------------- suppliers

    [HttpGet]
    [HasPermission(PermissionNames.MastersView)]
    public IActionResult Suppliers()
    {
        SetHeader("Suppliers", "Suppliers");

        return View(new SupplierListViewModel
        {
            Filter = new FilterBarModel
            {
                Placeholder = "Search supplier code, name, phone or email...",
                ClearUrl = Url.Action(nameof(Suppliers)),
                Selects = new[]
                {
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
    public async Task<IActionResult> SupplierList()
    {
        var request = DataTableRequest.FromRequest(Request);

        var page = await _supplierService.SearchAsync(new SupplierSearchQuery
        {
            Search = string.IsNullOrWhiteSpace(request.SearchValue) ? null : request.SearchValue,
            IsActive = bool.TryParse(Request.Form["isActive"], out var isActive) ? isActive : null,
            PageIndex = request.PageIndex,
            PageSize = request.PageSize,
            SortColumn = request.SortColumn,
            SortDirection = request.SortDirection
        });

        return Json(DataTableResponse<SupplierListItem>.Create(request.Draw, page.TotalCount, page.ToList()));
    }

    [HttpGet]
    [HasPermission(PermissionNames.SuppliersManage)]
    public IActionResult SupplierCreate()
    {
        SetHeader("New supplier", "Suppliers", Url.Action(nameof(Suppliers)), "New supplier");
        return View(new SupplierSaveViewModel());
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [HasPermission(PermissionNames.SuppliersManage)]
    public async Task<IActionResult> SupplierCreate(SupplierSaveViewModel model)
    {
        if (!ModelState.IsValid)
        {
            SetHeader("New supplier", "Suppliers", Url.Action(nameof(Suppliers)), "New supplier");
            return View(model);
        }

        try
        {
            await _supplierService.CreateAsync(ToSaveRequest(model));
            TempData.ToastSuccess($"The supplier '{model.Code}' was created.");
            return RedirectToAction(nameof(Suppliers));
        }
        catch (BusinessException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            SetHeader("New supplier", "Suppliers", Url.Action(nameof(Suppliers)), "New supplier");
            return View(model);
        }
    }

    [HttpGet]
    [HasPermission(PermissionNames.SuppliersManage)]
    public async Task<IActionResult> SupplierEdit(int id)
    {
        var supplier = await _supplierService.GetByIdAsync(id);
        if (supplier is null)
        {
            return NotFound();
        }

        SetHeader("Edit supplier", "Suppliers", Url.Action(nameof(Suppliers)), "Edit supplier");

        return View(new SupplierSaveViewModel
        {
            Id = supplier.Id,
            Code = supplier.Code,
            Name = supplier.Name,
            Phone = supplier.Phone,
            Email = supplier.Email,
            Address = supplier.Address,
            TaxNo = supplier.TaxNo,
            Country = supplier.Country,
            CurrencyCode = supplier.CurrencyCode,
            PaymentTermsDays = supplier.PaymentTermsDays,
            OpeningBalance = supplier.OpeningBalance,
            IsActive = supplier.IsActive
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [HasPermission(PermissionNames.SuppliersManage)]
    public async Task<IActionResult> SupplierEdit(SupplierSaveViewModel model)
    {
        if (!ModelState.IsValid)
        {
            SetHeader("Edit supplier", "Suppliers", Url.Action(nameof(Suppliers)), "Edit supplier");
            return View(model);
        }

        try
        {
            await _supplierService.UpdateAsync(model.Id, ToSaveRequest(model));
            TempData.ToastSuccess($"The supplier '{model.Code}' was saved.");
            return RedirectToAction(nameof(Suppliers));
        }
        catch (BusinessException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            SetHeader("Edit supplier", "Suppliers", Url.Action(nameof(Suppliers)), "Edit supplier");
            return View(model);
        }
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [HasPermission(PermissionNames.SuppliersManage)]
    public async Task<IActionResult> SupplierDelete(int id)
    {
        try
        {
            await _supplierService.DeleteAsync(id);
            TempData.ToastSuccess("The supplier was deleted.");
        }
        catch (BusinessException exception)
        {
            TempData.ToastError(exception.Message);
        }

        return RedirectToAction(nameof(Suppliers));
    }

    // ----------------------------------------------------------------- customers

    [HttpGet]
    [HasPermission(PermissionNames.MastersView)]
    public IActionResult Customers()
    {
        SetHeader("Customers", "Customers");

        return View(new CustomerListViewModel
        {
            Filter = new FilterBarModel
            {
                Placeholder = "Search customer code, name, phone or email...",
                ClearUrl = Url.Action(nameof(Customers)),
                Selects = new[]
                {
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
    public async Task<IActionResult> CustomerList()
    {
        var request = DataTableRequest.FromRequest(Request);

        var page = await _customerService.SearchAsync(new CustomerSearchQuery
        {
            Search = string.IsNullOrWhiteSpace(request.SearchValue) ? null : request.SearchValue,
            IsActive = bool.TryParse(Request.Form["isActive"], out var isActive) ? isActive : null,
            PageIndex = request.PageIndex,
            PageSize = request.PageSize,
            SortColumn = request.SortColumn,
            SortDirection = request.SortDirection
        });

        return Json(DataTableResponse<CustomerListItem>.Create(request.Draw, page.TotalCount, page.ToList()));
    }

    [HttpGet]
    [HasPermission(PermissionNames.CustomersManage)]
    public IActionResult CustomerCreate()
    {
        SetHeader("New customer", "Customers", Url.Action(nameof(Customers)), "New customer");
        return View(new CustomerSaveViewModel());
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [HasPermission(PermissionNames.CustomersManage)]
    public async Task<IActionResult> CustomerCreate(CustomerSaveViewModel model)
    {
        if (!ModelState.IsValid)
        {
            SetHeader("New customer", "Customers", Url.Action(nameof(Customers)), "New customer");
            return View(model);
        }

        try
        {
            await _customerService.CreateAsync(ToSaveRequest(model));
            TempData.ToastSuccess($"The customer '{model.Code}' was created.");
            return RedirectToAction(nameof(Customers));
        }
        catch (BusinessException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            SetHeader("New customer", "Customers", Url.Action(nameof(Customers)), "New customer");
            return View(model);
        }
    }

    [HttpGet]
    [HasPermission(PermissionNames.CustomersManage)]
    public async Task<IActionResult> CustomerEdit(int id)
    {
        var customer = await _customerService.GetByIdAsync(id);
        if (customer is null)
        {
            return NotFound();
        }

        SetHeader("Edit customer", "Customers", Url.Action(nameof(Customers)), "Edit customer");

        return View(new CustomerSaveViewModel
        {
            Id = customer.Id,
            Code = customer.Code,
            Name = customer.Name,
            Phone = customer.Phone,
            Email = customer.Email,
            Address = customer.Address,
            TaxNo = customer.TaxNo,
            Country = customer.Country,
            CurrencyCode = customer.CurrencyCode,
            PaymentTermsDays = customer.PaymentTermsDays,
            CreditLimit = customer.CreditLimit,
            OpeningBalance = customer.OpeningBalance,
            IsActive = customer.IsActive
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [HasPermission(PermissionNames.CustomersManage)]
    public async Task<IActionResult> CustomerEdit(CustomerSaveViewModel model)
    {
        if (!ModelState.IsValid)
        {
            SetHeader("Edit customer", "Customers", Url.Action(nameof(Customers)), "Edit customer");
            return View(model);
        }

        try
        {
            await _customerService.UpdateAsync(model.Id, ToSaveRequest(model));
            TempData.ToastSuccess($"The customer '{model.Code}' was saved.");
            return RedirectToAction(nameof(Customers));
        }
        catch (BusinessException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            SetHeader("Edit customer", "Customers", Url.Action(nameof(Customers)), "Edit customer");
            return View(model);
        }
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [HasPermission(PermissionNames.CustomersManage)]
    public async Task<IActionResult> CustomerDelete(int id)
    {
        try
        {
            await _customerService.DeleteAsync(id);
            TempData.ToastSuccess("The customer was deleted.");
        }
        catch (BusinessException exception)
        {
            TempData.ToastError(exception.Message);
        }

        return RedirectToAction(nameof(Customers));
    }

    // --------------------------------------------------------------- excel import

    [HttpGet]
    [HasPermission(PermissionNames.MastersManage)]
    public IActionResult Import()
    {
        SetHeader("Import master data", "Import");
        return View(new ImportViewModel());
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [HasPermission(PermissionNames.MastersManage)]
    public async Task<IActionResult> Import(ImportViewModel model)
    {
        SetHeader("Import master data", "Import");

        if (model.File is null || model.File.Length == 0)
        {
            ModelState.AddModelError(nameof(model.File), "Choose an Excel file (.xlsx).");
            return View(model);
        }

        if (!string.Equals(Path.GetExtension(model.File.FileName), ".xlsx", StringComparison.OrdinalIgnoreCase))
        {
            ModelState.AddModelError(nameof(model.File), "Only .xlsx workbooks are supported.");
            return View(model);
        }

        ImportOutcome outcome;

        try
        {
            await using var stream = model.File.OpenReadStream();
            outcome = await _importService.ImportAsync(model.Type, stream);
        }
        catch (BusinessException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            return View(model);
        }

        if (!outcome.Succeeded)
        {
            model.Errors = outcome.Errors;
            return View(model);
        }

        TempData.ToastSuccess(
            $"{outcome.ImportedCount} {model.Type.ToDisplayName().ToLowerInvariant()} were imported.");

        return RedirectToAction(model.Type switch
        {
            ImportType.Items => nameof(Items),
            ImportType.Suppliers => nameof(Suppliers),
            _ => nameof(Customers)
        });
    }

    [HttpGet]
    [HasPermission(PermissionNames.MastersManage)]
    public IActionResult ImportTemplate(ImportType type)
    {
        var bytes = _importService.CreateTemplate(type);

        return File(
            bytes,
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            $"{type}-import-template.xlsx");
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

    private void SetItemFormHeader(ItemType itemType, bool isEdit)
    {
        var isSelling = itemType == ItemType.Finished;
        var parentTitle = isSelling ? "Items" : "Raw Materials";
        var parentAction = isSelling ? nameof(Items) : nameof(RawMaterials);
        var pageTitle = isEdit
            ? (isSelling ? "Edit item" : "Edit raw material")
            : (isSelling ? "New item" : "New raw material");

        SetHeader(pageTitle, parentTitle, Url.Action(parentAction), pageTitle);
    }

    private async Task<ItemSaveViewModel> BuildItemModelAsync(ItemSaveViewModel model)
    {
        model.AvailableUoms = await _uomService.GetAllAsync();
        model.AvailableCategories = await _categoryService.GetAllAsync();
        return model;
    }

    private static SupplierSaveRequest ToSaveRequest(SupplierSaveViewModel model) => new()
    {
        Code = model.Code,
        Name = model.Name,
        Phone = model.Phone,
        Email = model.Email,
        Address = model.Address,
        TaxNo = model.TaxNo,
        Country = model.Country,
        CurrencyCode = model.CurrencyCode,
        PaymentTermsDays = model.PaymentTermsDays,
        OpeningBalance = model.OpeningBalance,
        IsActive = model.IsActive
    };

    private static CustomerSaveRequest ToSaveRequest(CustomerSaveViewModel model) => new()
    {
        Code = model.Code,
        Name = model.Name,
        Phone = model.Phone,
        Email = model.Email,
        Address = model.Address,
        TaxNo = model.TaxNo,
        Country = model.Country,
        CurrencyCode = model.CurrencyCode,
        PaymentTermsDays = model.PaymentTermsDays,
        CreditLimit = model.CreditLimit,
        OpeningBalance = model.OpeningBalance,
        IsActive = model.IsActive
    };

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
