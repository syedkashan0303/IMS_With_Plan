using IMS.Core.Exceptions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.ViewFeatures;

namespace IMS.Web.Filters;

/// <summary>
/// Converts <see cref="BusinessException"/> into a toast message (browser) or a JSON error (AJAX)
/// instead of an unhandled server error.
/// </summary>
public sealed class BusinessExceptionFilter : IExceptionFilter
{
    private readonly ILogger<BusinessExceptionFilter> _logger;
    private readonly ITempDataDictionaryFactory _tempDataFactory;

    public BusinessExceptionFilter(ILogger<BusinessExceptionFilter> logger, ITempDataDictionaryFactory tempDataFactory)
    {
        _logger = logger;
        _tempDataFactory = tempDataFactory;
    }

    public void OnException(ExceptionContext context)
    {
        if (context.Exception is not BusinessException exception)
        {
            return;
        }

        _logger.LogWarning(exception, "Business rule violation on {Path}", context.HttpContext.Request.Path);

        context.ExceptionHandled = true;

        var isAjax = string.Equals(
            context.HttpContext.Request.Headers.XRequestedWith,
            "XMLHttpRequest",
            StringComparison.OrdinalIgnoreCase);

        if (isAjax)
        {
            context.Result = new JsonResult(new { success = false, message = exception.Message })
            {
                StatusCode = StatusCodes.Status400BadRequest
            };
            return;
        }

        var tempData = _tempDataFactory.GetTempData(context.HttpContext);
        tempData["Toast.Error"] = exception.Message;

        var referer = context.HttpContext.Request.Headers.Referer.ToString();
        var target = !string.IsNullOrEmpty(referer) && Uri.TryCreate(referer, UriKind.Absolute, out var uri)
            ? uri.PathAndQuery
            : "/";
        context.Result = new RedirectResult(target);
    }
}
