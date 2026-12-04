using IMS.Core.Domain.Common;

namespace IMS.Core.Domain.Masters;

/// <summary>
/// Optional hierarchy for items (for example <c>Buttons</c> → <c>Plastic buttons</c>).
/// </summary>
public class ItemCategory : BaseEntity
{
    public string Name { get; set; } = string.Empty;

    public int? ParentId { get; set; }

    public ItemCategory? Parent { get; set; }

    public ICollection<ItemCategory> Children { get; set; } = new List<ItemCategory>();
}
