using IMS.Core.Constants;
using IMS.Service.Security;
using IMS.Web.Authorization;
using IMS.Web.Infrastructure;
using IMS.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace IMS.Web.Areas.Admin.Controllers;

[Area("Admin")]
[Authorize]
[HasPermission(PermissionNames.LoginHistoryView)]
public class LoginHistoryController : Controller
{
    private readonly IAuthService _authService;

    public LoginHistoryController(IAuthService authService)
    {
        _authService = authService;
    }

    [HttpGet]
    public IActionResult Index()
    {
        ViewData["Title"] = "Login History";
        ViewData["Breadcrumbs"] = new List<BreadcrumbItem> { new("Home", "/"), new("Administration"), new("Login History") };

        return View(new FilterBarModel
        {
            Placeholder = "Search user or IP address...",
            ClearUrl = Url.Action(nameof(Index)),
            Selects = new[]
            {
                new FilterSelect(
                    "ims-filter-result",
                    "Result",
                    "succeeded",
                    new[] { new FilterOption("true", "Successful"), new FilterOption("false", "Failed") })
            }
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> List()
    {
        var request = DataTableRequest.FromRequest(Request);
        bool? succeeded = bool.TryParse(Request.Form["succeeded"].ToString(), out var parsed) ? parsed : null;

        var page = await _authService.SearchLoginHistoryAsync(new LoginHistoryQuery
        {
            Search = string.IsNullOrWhiteSpace(request.SearchValue) ? null : request.SearchValue,
            Succeeded = succeeded,
            PageIndex = request.PageIndex,
            PageSize = Math.Min(request.PageSize, 100)
        });

        return Json(DataTableResponse<LoginHistoryListItem>.Create(request.Draw, page.TotalCount, page.ToList()));
    }
}
