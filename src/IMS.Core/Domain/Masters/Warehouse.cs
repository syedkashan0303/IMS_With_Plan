using IMS.Core.Domain.Common;
using IMS.Core.Enums;

namespace IMS.Core.Domain.Masters;

/// <summary>
/// Physical stock location (raw material store, WIP, finished goods or scrap).
/// </summary>
public class Warehouse : BaseEntity
{
    public string Name { get; set; } = string.Empty;

    public WarehouseType Type { get; set; } = WarehouseType.RawMaterialStore;
}
