using IMS.Core.Domain.Common;
using IMS.Core.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace IMS.Service.Data;

/// <summary>
/// EF Core implementation of the generic repository. Soft deleted entities are flagged instead of removed.
/// </summary>
public class EfRepository<TEntity> : IRepository<TEntity>
    where TEntity : class
{
    private readonly AppDbContext _dbContext;
    private readonly DbSet<TEntity> _entities;

    public EfRepository(AppDbContext dbContext)
    {
        _dbContext = dbContext;
        _entities = dbContext.Set<TEntity>();
    }

    public IQueryable<TEntity> Table => _entities;

    public IQueryable<TEntity> TableNoTracking => _entities.AsNoTracking();

    public Task<TEntity?> GetByIdAsync(int id) => _entities.FindAsync(id).AsTask();

    public async Task<IReadOnlyList<TEntity>> GetAllAsync() => await _entities.ToListAsync();

    public async Task InsertAsync(TEntity entity)
    {
        await _entities.AddAsync(entity);
        await _dbContext.SaveChangesAsync();
    }

    public async Task InsertRangeAsync(IEnumerable<TEntity> entities)
    {
        await _entities.AddRangeAsync(entities);
        await _dbContext.SaveChangesAsync();
    }

    public async Task UpdateAsync(TEntity entity)
    {
        _entities.Update(entity);
        await _dbContext.SaveChangesAsync();
    }

    public async Task DeleteAsync(TEntity entity)
    {
        if (entity is ISoftDelete softDelete)
        {
            softDelete.IsDeleted = true;
            _entities.Update(entity);
        }
        else
        {
            _entities.Remove(entity);
        }

        await _dbContext.SaveChangesAsync();
    }

    public async Task<bool> AnyAsync(Func<IQueryable<TEntity>, IQueryable<TEntity>>? query = null)
    {
        var source = query is null ? _entities : query(_entities);
        return await source.AnyAsync();
    }

    public async Task<int> CountAsync(Func<IQueryable<TEntity>, IQueryable<TEntity>>? query = null)
    {
        var source = query is null ? _entities : query(_entities);
        return await source.CountAsync();
    }
}
