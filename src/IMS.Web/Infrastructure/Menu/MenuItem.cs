namespace IMS.Web.Infrastructure.Menu;

/// <summary>
/// One node of the sidebar. A node is only rendered when the user holds <see cref="Permission"/>
/// (or, for a parent, at least one child is visible).
/// </summary>
public sealed class MenuItem
{
    public string Title { get; init; } = string.Empty;

    public string Icon { get; init; } = "bi-circle";

    public string? Url { get; init; }

    public IReadOnlyList<string> ActivePrefixes { get; init; } = Array.Empty<string>();

    public bool ExactMatchOnly { get; init; }

    public string? Permission { get; init; }

    public List<MenuItem> Children { get; init; } = new();

    public bool IsActive { get; set; }

    public bool IsOpen => IsActive || Children.Any(child => child.IsActive);
}
