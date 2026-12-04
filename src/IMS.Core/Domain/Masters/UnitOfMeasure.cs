using IMS.Core.Domain.Common;

namespace IMS.Core.Domain.Masters;

/// <summary>
/// Unit of measure master (Pcs, Dozen, Gross, Kg, Carton...). Conversions are per item.
/// </summary>
public class UnitOfMeasure : BaseEntity
{
    public string Name { get; set; } = string.Empty;
}
