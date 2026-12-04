using IMS.Core.Constants;
using IMS.Core.Exceptions;
using IMS.Core.Interfaces;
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
[HasPermission(PermissionNames.UsersManage)]
public class UsersController : Controller
{
    private const int MaxPageSize = 100;

    private readonly IUserService _userService;
    private readonly IRoleService _roleService;
    private readonly IWorkContext _workContext;

    public UsersController(IUserService userService, IRoleService roleService, IWorkContext workContext)
    {
        _userService = userService;
        _roleService = roleService;
        _workContext = workContext;
    }

    [HttpGet]
    public async Task<IActionResult> Index()
    {
        var roles = await _roleService.GetAllAsync();

        ViewData["Title"] = "Users";
        ViewData["Breadcrumbs"] = new List<BreadcrumbItem> { new("Home", "/"), new("Administration"), new("Users") };

        var model = new UserListViewModel
        {
            Filter = new FilterBarModel
            {
                Placeholder = "Search name, user name or email...",
                ClearUrl = Url.Action(nameof(Index)),
                Selects = new[]
                {
                    new FilterSelect(
                        "ims-filter-role",
                        "Role",
                        "roleId",
                        roles.Select(r => new FilterOption(r.Id.ToString(), r.Name ?? string.Empty)).ToArray()),
                    new FilterSelect(
                        "ims-filter-status",
                        "Status",
                        "isActive",
                        new[] { new FilterOption("true", "Active"), new FilterOption("false", "Inactive") })
                }
            }
        };

        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> List()
    {
        var request = DataTableRequest.FromRequest(Request);

        int? roleId = int.TryParse(Request.Form["roleId"].ToString(), out var parsedRoleId) ? parsedRoleId : null;
        bool? isActive = bool.TryParse(Request.Form["isActive"].ToString(), out var parsedActive) ? parsedActive : null;

        var page = await _userService.SearchAsync(new UserSearchQuery
        {
            Search = string.IsNullOrWhiteSpace(request.SearchValue) ? null : request.SearchValue,
            RoleId = roleId,
            IsActive = isActive,
            PageIndex = request.PageIndex,
            PageSize = Math.Min(request.PageSize, MaxPageSize),
            SortColumn = request.SortColumn,
            SortDirection = request.SortDirection
        });

        return Json(DataTableResponse<UserListItem>.Create(request.Draw, page.TotalCount, page.ToList()));
    }

    [HttpGet]
    public async Task<IActionResult> Create()
    {
        ViewData["Title"] = "New user";
        ViewData["Breadcrumbs"] = new List<BreadcrumbItem>
        {
            new("Home", "/"), new("Administration"), new("Users", Url.Action(nameof(Index))), new("New user")
        };

        return View(new UserCreateViewModel { AvailableRoles = await _roleService.GetAllAsync() });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(UserCreateViewModel model)
    {
        if (!ModelState.IsValid)
        {
            model.AvailableRoles = await _roleService.GetAllAsync();
            return View(model);
        }

        try
        {
            await _userService.CreateAsync(new UserCreateRequest
            {
                FirstName = model.FirstName,
                LastName = model.LastName,
                UserName = model.UserName,
                Email = model.Email,
                PhoneNumber = model.PhoneNumber,
                Password = model.Password,
                MustChangePassword = model.MustChangePassword,
                RoleIds = model.RoleIds
            });

            TempData.ToastSuccess($"User '{model.UserName}' was created.");
            return RedirectToAction(nameof(Index));
        }
        catch (BusinessException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            model.AvailableRoles = await _roleService.GetAllAsync();
            return View(model);
        }
    }

    [HttpGet]
    public async Task<IActionResult> Edit(int id)
    {
        var data = await _userService.GetForEditAsync(id);
        if (data is null)
        {
            return NotFound();
        }

        ViewData["Title"] = "Edit user";
        ViewData["Breadcrumbs"] = new List<BreadcrumbItem>
        {
            new("Home", "/"), new("Administration"), new("Users", Url.Action(nameof(Index))), new("Edit user")
        };

        return View(new UserEditViewModel
        {
            Id = data.User.Id,
            FirstName = data.User.FirstName,
            LastName = data.User.LastName,
            UserName = data.User.UserName ?? string.Empty,
            Email = data.User.Email ?? string.Empty,
            PhoneNumber = data.User.PhoneNumber,
            IsActive = data.User.IsActive,
            RoleIds = data.RoleIds.ToList(),
            AvailableRoles = await _roleService.GetAllAsync()
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(UserEditViewModel model)
    {
        if (!ModelState.IsValid)
        {
            model.AvailableRoles = await _roleService.GetAllAsync();
            return View(model);
        }

        if (_workContext.UserId == model.Id && !model.IsActive)
        {
            ModelState.AddModelError(string.Empty, "You cannot deactivate your own account.");
            model.AvailableRoles = await _roleService.GetAllAsync();
            return View(model);
        }

        try
        {
            await _userService.UpdateAsync(model.Id, new UserUpdateRequest
            {
                FirstName = model.FirstName,
                LastName = model.LastName,
                Email = model.Email,
                PhoneNumber = model.PhoneNumber,
                IsActive = model.IsActive,
                RoleIds = model.RoleIds
            });

            TempData.ToastSuccess("User details were saved.");
            return RedirectToAction(nameof(Index));
        }
        catch (BusinessException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            model.AvailableRoles = await _roleService.GetAllAsync();
            return View(model);
        }
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SetActive(int id, bool isActive)
    {
        if (_workContext.UserId == id && !isActive)
        {
            TempData.ToastError("You cannot deactivate your own account.");
            return RedirectToAction(nameof(Index));
        }

        try
        {
            await _userService.SetActiveAsync(id, isActive);
            TempData.ToastSuccess(isActive ? "The user was activated." : "The user was deactivated.");
        }
        catch (BusinessException exception)
        {
            TempData.ToastError(exception.Message);
        }

        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> ResetPassword(int id)
    {
        var user = await _userService.GetByIdAsync(id);
        if (user is null)
        {
            return NotFound();
        }

        ViewData["Title"] = "Reset password";
        ViewData["Breadcrumbs"] = new List<BreadcrumbItem>
        {
            new("Home", "/"), new("Administration"), new("Users", Url.Action(nameof(Index))), new("Reset password")
        };

        return View(new ResetPasswordViewModel { UserId = user.Id, UserName = user.UserName ?? string.Empty });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ResetPassword(ResetPasswordViewModel model)
    {
        if (!ModelState.IsValid)
        {
            return View(model);
        }

        try
        {
            await _userService.ResetPasswordAsync(model.UserId, model.NewPassword, model.MustChangePassword);
            TempData.ToastSuccess($"The password for '{model.UserName}' was reset.");
            return RedirectToAction(nameof(Index));
        }
        catch (BusinessException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            return View(model);
        }
    }
}
