using Microsoft.AspNetCore.Mvc.ViewFeatures;

namespace IMS.Web.Infrastructure;

/// <summary>Toast message keys consumed by the layout and rendered by site.js.</summary>
public static class TempDataExtensions
{
    public const string SuccessKey = "Toast.Success";
    public const string ErrorKey = "Toast.Error";
    public const string WarningKey = "Toast.Warning";
    public const string InfoKey = "Toast.Info";

    public static void ToastSuccess(this ITempDataDictionary tempData, string message) =>
        tempData[SuccessKey] = message;

    public static void ToastError(this ITempDataDictionary tempData, string message) =>
        tempData[ErrorKey] = message;

    public static void ToastWarning(this ITempDataDictionary tempData, string message) =>
        tempData[WarningKey] = message;

    public static void ToastInfo(this ITempDataDictionary tempData, string message) =>
        tempData[InfoKey] = message;
}
