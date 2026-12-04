using System.ComponentModel.DataAnnotations;
using IMS.Service.Security;
using IMS.Web.Models;

namespace IMS.Web.ViewModels;

public sealed class RoleListViewModel
{
    public FilterBarModel Filter { get; init; } = new();
}

public sealed class RoleFormViewModel
{
    public int? Id { get; set; }

    [Required(ErrorMessage = "Role name is required.")]
    [StringLength(100, ErrorMessage = "The role name cannot be longer than 100 characters.")]
    [Display(Name = "Role name")]
    public string Name { get; set; } = string.Empty;

    [StringLength(500)]
    [Display(Name = "Description")]
    public string? Description { get; set; }

    [Display(Name = "Permissions")]
    public List<string> SelectedPermissions { get; set; } = new();

    public IReadOnlyList<PermissionGroup> PermissionGroups { get; set; } = Array.Empty<PermissionGroup>();

    public bool IsSystemRole { get; set; }

    public bool IsAdminRole { get; set; }

    public bool IsEdit => Id.HasValue;
}
