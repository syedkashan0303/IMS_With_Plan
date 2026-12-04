using IMS.Web.Infrastructure.Menu;
using Microsoft.AspNetCore.Mvc;

namespace IMS.Web.ViewComponents;

/// <summary>Renders the permission-filtered sidebar.</summary>
public class SidebarViewComponent : ViewComponent
{
    private readonly IMenuService _menuService;

    public SidebarViewComponent(IMenuService menuService)
    {
        _menuService = menuService;
    }

    public async Task<IViewComponentResult> InvokeAsync()
    {
        var path = HttpContext.Request.Path.Value ?? "/";
        var menu = await _menuService.GetMenuAsync(path);
        return View(menu);
    }
}
