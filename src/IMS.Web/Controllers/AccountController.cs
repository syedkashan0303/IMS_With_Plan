using IMS.Core.Exceptions;
using IMS.Core.Interfaces;
using IMS.Service.Security;
using IMS.Web.Infrastructure;
using IMS.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace IMS.Web.Controllers;

/// <summary>Sign-in, sign-out and password screens.</summary>
public class AccountController : Controller
{
    private readonly IAuthService _authService;
    private readonly IUserService _userService;
    private readonly IWorkContext _workContext;

    public AccountController(IAuthService authService, IUserService userService, IWorkContext workContext)
    {
        _authService = authService;
        _userService = userService;
        _workContext = workContext;
    }

    [HttpGet]
    [AllowAnonymous]
    public IActionResult Login(string? returnUrl = null)
    {
        if (User.Identity?.IsAuthenticated == true)
        {
            return RedirectToAction("Index", "Dashboard");
        }

        ViewData["ReturnUrl"] = returnUrl;
        return View(new LoginViewModel());
    }

    [HttpPost]
    [AllowAnonymous]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Login(LoginViewModel model, string? returnUrl = null)
    {
        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var result = await _authService.LoginAsync(model.UserNameOrEmail, model.Password, model.RememberMe);

        if (!result.Succeeded)
        {
            ModelState.AddModelError(string.Empty, result.Message ?? "Sign-in failed.");
            return View(model);
        }

        if (result.MustChangePassword)
        {
            TempData.ToastWarning("You must change your password before continuing.");
            return RedirectToAction(nameof(ChangePassword));
        }

        if (!string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl))
        {
            return Redirect(returnUrl);
        }

        return RedirectToAction("Index", "Dashboard");
    }

    [HttpPost]
    [Authorize]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout()
    {
        await _authService.LogoutAsync();
        return RedirectToAction(nameof(Login));
    }

    [HttpGet]
    [AllowAnonymous]
    public IActionResult AccessDenied() => View();

    [HttpGet]
    [Authorize]
    public IActionResult ChangePassword(bool forced = false)
    {
        ViewData["Forced"] = forced;
        return View(new ChangePasswordViewModel());
    }

    [HttpPost]
    [Authorize]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ChangePassword(ChangePasswordViewModel model, bool forced = false)
    {
        ViewData["Forced"] = forced;

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        if (_workContext.UserId is not { } userId)
        {
            return Challenge();
        }

        try
        {
            await _userService.ChangePasswordAsync(userId, model.CurrentPassword, model.NewPassword);
            await _authService.RefreshSignInAsync(userId);

            TempData.ToastSuccess("Your password has been changed.");
            return RedirectToAction("Index", "Dashboard");
        }
        catch (BusinessException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            return View(model);
        }
    }
}
