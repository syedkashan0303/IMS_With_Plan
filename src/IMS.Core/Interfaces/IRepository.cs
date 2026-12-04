namespace IMS.Core.Interfaces;

/// <summary>
/// Generic persistence abstraction. Business services depend on this instead of DbContext.
/// </summary>
public interface IRepository<TEntity>
    where TEntity : class
{
    /// <summary>Tracked queryable for the entity.</summary>
    IQueryable<TEntity> Table { get; }

    /// <summary>Untracked queryable for read-only scenarios.</summary>
    IQueryable<TEntity> TableNoTracking { get; }

    Task<TEntity?> GetByIdAsync(int id);

    Task<IReadOnlyList<TEntity>> GetAllAsync();

    Task InsertAsync(TEntity entity);

    Task InsertRangeAsync(IEnumerable<TEntity> entities);

    Task UpdateAsync(TEntity entity);

    /// <summary>Soft deletes the entity when it implements <c>ISoftDelete</c>, otherwise removes it.</summary>
    Task DeleteAsync(TEntity entity);

    Task<bool> AnyAsync(Func<IQueryable<TEntity>, IQueryable<TEntity>>? query = null);

    Task<int> CountAsync(Func<IQueryable<TEntity>, IQueryable<TEntity>>? query = null);
}
