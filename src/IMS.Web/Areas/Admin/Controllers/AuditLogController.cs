using IMS.Core.Constants;
using IMS.Core.Enums;
using IMS.Service.Logging;
using IMS.Web.Authorization;
using IMS.Web.Infrastructure;
using IMS.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace IMS.Web.Areas.Admin.Controllers;

[Area("Admin")]
[Authorize]
[HasPermission(PermissionNames.AuditView)]
public class AuditLogController : Controller
{
    private readonly IAuditService _auditService;

    public AuditLogController(IAuditService auditService)
    {
        _auditService = auditService;
    }

    [HttpGet]
    public async Task<IActionResult> Index()
    {
        ViewData["Title"] = "Audit Log";
        ViewData["Breadcrumbs"] = new List<BreadcrumbItem> { new("Home", "/"), new("Administration"), new("Audit Log") };

        var entityNames = await _auditService.GetEntityNamesAsync();

        return View(new FilterBarModel
        {
            Placeholder = "Search user, entity or id...",
            ClearUrl = Url.Action(nameof(Index)),
            Selects = new[]
            {
                new FilterSelect(
                    "ims-filter-entity",
                    "Entity",
                    "entityName",
                    entityNames.Select(n => new FilterOption(n, n)).ToArray()),
                new FilterSelect(
                    "ims-filter-action",
                    "Action",
                    "action",
                    new[]
                    {
                        new FilterOption(((int)AuditAction.Added).ToString(), "Added"),
                        new FilterOption(((int)AuditAction.Modified).ToString(), "Modified"),
                        new FilterOption(((int)AuditAction.Deleted).ToString(), "Deleted")
                    })
            }
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> List()
    {
        var request = DataTableRequest.FromRequest(Request);

        AuditAction? action = int.TryParse(Request.Form["action"].ToString(), out var parsedAction)
                              && Enum.IsDefined(typeof(AuditAction), parsedAction)
            ? (AuditAction)parsedAction
            : null;

        var entityName = Request.Form["entityName"].ToString();

        var page = await _auditService.SearchAsync(new AuditLogQuery
        {
            Search = string.IsNullOrWhiteSpace(request.SearchValue) ? null : request.SearchValue,
            EntityName = string.IsNullOrWhiteSpace(entityName) ? null : entityName,
            Action = action,
            PageIndex = request.PageIndex,
            PageSize = Math.Min(request.PageSize, 100)
        });

        var data = page.Select(log => new
        {
            log.Id,
            log.TimestampUtc,
            log.UserName,
            Action = log.Action.ToString(),
            log.EntityName,
            log.EntityId,
            log.IpAddress,
            log.OldValues,
            log.NewValues
        }).ToList();

        return Json(DataTableResponse<object>.Create(request.Draw, page.TotalCount, data));
    }
}
