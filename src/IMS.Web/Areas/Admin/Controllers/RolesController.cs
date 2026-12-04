using IMS.Core.Constants;
using IMS.Core.Exceptions;
using IMS.Service.Security;
using IMS.Web.Authorization;
using IMS.Web.Infrastructure;
using IMS.Web.Models;
using IMS.Web.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace IMS.Web.Areas.Admin.Controllers;

[Area("Admin")]
[Authorize]
[HasPermission(PermissionNames.RolesManage)]
public class RolesController : Controller
{
    private const int MaxPageSize = 100;

    private readonly IRoleService _roleService;
    private readonly IPermissionService _permissionService;

    public RolesController(IRoleService roleService, IPermissionService permissionService)
    {
        _roleService = roleService;
        _permissionService = permissionService;
    }

    [HttpGet]
    public IActionResult Index()
    {
        ViewData["Title"] = "Roles & Permissions";
        ViewData["Breadcrumbs"] = new List<BreadcrumbItem> { new("Home", "/"), new("Administration"), new("Roles") };

        return View(new RoleListViewModel
        {
            Filter = new FilterBarModel
            {
                Placeholder = "Search roles...",
                ClearUrl = Url.Action(nameof(Index))
            }
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> List()
    {
        var request = DataTableRequest.FromRequest(Request);

        var page = await _roleService.SearchAsync(new RoleSearchQuery
        {
            Search = string.IsNullOrWhiteSpace(request.SearchValue) ? null : request.SearchValue,
            PageIndex = request.PageIndex,
            PageSize = Math.Min(request.PageSize, MaxPageSize),
            SortColumn = request.SortColumn,
            SortDirection = request.SortDirection
        });

        return Json(DataTableResponse<RoleListItem>.Create(request.Draw, page.TotalCount, page.ToList()));
    }

    [HttpGet]
    public async Task<IActionResult> Create()
    {
        ViewData["Title"] = "New role";
        ViewData["Breadcrumbs"] = new List<BreadcrumbItem>
        {
            new("Home", "/"), new("Administration"), new("Roles", Url.Action(nameof(Index))), new("New role")
        };

        return View("Form", new RoleFormViewModel
        {
            PermissionGroups = await _permissionService.GetGroupsAsync()
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(RoleFormViewModel model)
    {
        if (!ModelState.IsValid)
        {
            model.PermissionGroups = await _permissionService.GetGroupsAsync();
            return View("Form", model);
        }

        try
        {
            await _roleService.CreateAsync(new RoleSaveRequest
            {
                Name = model.Name,
                Description = model.Description,
                Permissions = model.SelectedPermissions
            });

            TempData.ToastSuccess($"Role '{model.Name}' was created.");
            return RedirectToAction(nameof(Index));
        }
        catch (BusinessException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            model.PermissionGroups = await _permissionService.GetGroupsAsync();
            return View("Form", model);
        }
    }

    [HttpGet]
    public async Task<IActionResult> Edit(int id)
    {
        var data = await _roleService.GetForEditAsync(id);
        if (data is null)
        {
            return NotFound();
        }

        ViewData["Title"] = "Edit role";
        ViewData["Breadcrumbs"] = new List<BreadcrumbItem>
        {
            new("Home", "/"), new("Administration"), new("Roles", Url.Action(nameof(Index))), new("Edit role")
        };

        return View("Form", new RoleFormViewModel
        {
            Id = data.Role.Id,
            Name = data.Role.Name ?? string.Empty,
            Description = data.Role.Description,
            IsSystemRole = data.Role.IsSystemRole,
            IsAdminRole = string.Equals(data.Role.Name, DefaultRoles.Admin, StringComparison.OrdinalIgnoreCase),
            SelectedPermissions = data.Permissions.ToList(),
            PermissionGroups = await _permissionService.GetGroupsAsync()
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(RoleFormViewModel model)
    {
        if (!model.Id.HasValue)
        {
            return BadRequest();
        }

        if (!ModelState.IsValid)
        {
            model.PermissionGroups = await _permissionService.GetGroupsAsync();
            return View("Form", model);
        }

        try
        {
            await _roleService.UpdateAsync(model.Id.Value, new RoleSaveRequest
            {
                Name = model.Name,
                Description = model.Description,
                Permissions = model.SelectedPermissions
            });

            TempData.ToastSuccess($"Role '{model.Name}' was saved.");
            return RedirectToAction(nameof(Index));
        }
        catch (BusinessException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            model.PermissionGroups = await _permissionService.GetGroupsAsync();
            var current = await _roleService.GetByIdAsync(model.Id.Value);
            model.IsSystemRole = current?.IsSystemRole ?? false;
            model.IsAdminRole = string.Equals(current?.Name, DefaultRoles.Admin, StringComparison.OrdinalIgnoreCase);
            return View("Form", model);
        }
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id)
    {
        try
        {
            await _roleService.DeleteAsync(id);
            TempData.ToastSuccess("The role was deleted.");
        }
        catch (BusinessException exception)
        {
            TempData.ToastError(exception.Message);
        }

        return RedirectToAction(nameof(Index));
    }
}
