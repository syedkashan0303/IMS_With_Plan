using System.ComponentModel.DataAnnotations;

namespace IMS.Web.Models;

/// <summary>One entry of the page breadcrumb.</summary>
public sealed record BreadcrumbItem(string Text, string? Url = null);

/// <summary>Column definition rendered by the <c>_DataTable</c> partial.</summary>
public sealed record DataTableColumn(
    string Title,
    string Data,
    string? ClassName = null,
    bool Orderable = true,
    string? Width = null);

/// <summary>Configuration for a server-side DataTable.</summary>
public sealed class DataTableModel
{
    public string Id { get; init; } = "ims-data-table";

    public string AjaxUrl { get; init; } = string.Empty;

    public IReadOnlyList<DataTableColumn> Columns { get; init; } = Array.Empty<DataTableColumn>();

    /// <summary>Data field of the initially sorted column (must match one of the columns).</summary>
    public string? OrderColumn { get; init; }

    public string OrderDirection { get; init; } = "asc";

    public int PageLength { get; init; } = 10;

    public string EmptyMessage { get; init; } = "No records found.";
}

/// <summary>Content of the <c>_StatusBadge</c> partial.</summary>
public sealed record StatusBadgeModel(string Text, string Variant = "secondary", string? Icon = null);

/// <summary>Option of a filter dropdown.</summary>
public sealed record FilterOption(string Value, string Text, bool Selected = false);

/// <summary>Dropdown shown in the filter bar.</summary>
public sealed record FilterSelect(
    string Id,
    string Label,
    string FilterKey,
    IReadOnlyList<FilterOption> Options);

/// <summary>Content of the <c>_FilterBar</c> partial.</summary>
public sealed class FilterBarModel
{
    public string Placeholder { get; init; } = "Search...";

    public string? Search { get; init; }

    public string? ClearUrl { get; init; }

    public IReadOnlyList<FilterSelect> Selects { get; init; } = Array.Empty<FilterSelect>();
}

/// <summary>Placeholder page for a module that is not implemented yet.</summary>
public sealed class PlaceholderViewModel
{
    public PlaceholderViewModel(string title, string module, string requiredPermission)
    {
        Title = title;
        Module = module;
        RequiredPermission = requiredPermission;
    }

    public string Title { get; }

    public string Module { get; }

    public string RequiredPermission { get; }
}

/// <summary>Login form.</summary>
public sealed class LoginViewModel
{
    [Required(ErrorMessage = "User name or email is required.")]
    [Display(Name = "User name or email")]
    public string UserNameOrEmail { get; set; } = string.Empty;

    [Required(ErrorMessage = "Password is required.")]
    [DataType(DataType.Password)]
    public string Password { get; set; } = string.Empty;

    [Display(Name = "Remember me")]
    public bool RememberMe { get; set; }
}

/// <summary>Change password form.</summary>
public sealed class ChangePasswordViewModel
{
    [Required(ErrorMessage = "Current password is required.")]
    [DataType(DataType.Password)]
    [Display(Name = "Current password")]
    public string CurrentPassword { get; set; } = string.Empty;

    [Required(ErrorMessage = "New password is required.")]
    [StringLength(100, MinimumLength = 8, ErrorMessage = "The password must be at least 8 characters long.")]
    [DataType(DataType.Password)]
    [Display(Name = "New password")]
    public string NewPassword { get; set; } = string.Empty;

    [Required(ErrorMessage = "Please confirm the new password.")]
    [DataType(DataType.Password)]
    [Compare(nameof(NewPassword), ErrorMessage = "The passwords do not match.")]
    [Display(Name = "Confirm new password")]
    public string ConfirmPassword { get; set; } = string.Empty;
}
