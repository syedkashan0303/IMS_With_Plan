namespace IMS.Core.Domain.Common;

/// <summary>
/// Audit columns shared by every persisted entity.
/// </summary>
public interface IAuditable
{
    DateTime CreatedAtUtc { get; set; }

    int? CreatedByUserId { get; set; }

    DateTime? UpdatedAtUtc { get; set; }

    int? UpdatedByUserId { get; set; }
}

/// <summary>
/// Marker for entities that are soft deleted. EF Core configurations add a global query filter.
/// </summary>
public interface ISoftDelete
{
    bool IsDeleted { get; set; }
}

/// <summary>
/// Base class for all entities of the application (plain POCO, no EF attributes).
/// </summary>
public abstract class BaseEntity : IAuditable, ISoftDelete
{
    public int Id { get; set; }

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

    public int? CreatedByUserId { get; set; }

    public DateTime? UpdatedAtUtc { get; set; }

    public int? UpdatedByUserId { get; set; }

    public bool IsDeleted { get; set; }
}
