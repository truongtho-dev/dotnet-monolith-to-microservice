using Microsoft.EntityFrameworkCore;

namespace PDX.Core.Ddd;

// EF Core base implementation of IRepository<T>. Concrete repositories inherit it and add their own
// query methods (and may override the virtuals, e.g. to Include related data).
public abstract class GenericRepository<T> : IRepository<T> where T : AggregateRoot
{
    protected DbContext DbContext { get; }
    protected DbSet<T> Set => DbContext.Set<T>();

    protected GenericRepository(DbContext dbContext) => DbContext = dbContext;

    public virtual Task<T?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
        => Set.FirstOrDefaultAsync(e => e.Id == id, cancellationToken);

    public virtual async Task AddAsync(T entity, CancellationToken cancellationToken = default)
        => await Set.AddAsync(entity, cancellationToken);

    public virtual void Remove(T entity) => Set.Remove(entity);

    public IQueryable<T> Query() => Set.AsQueryable();

    // Repository-as-Unit-of-Work: the DbContext IS the unit of work (its change tracker + SaveChanges
    // commit all tracked changes atomically). All repositories in a scope share that one scoped
    // DbContext, so this commits EVERY pending change across all aggregates in a single transaction —
    // not just this aggregate. That is why no separate IUnitOfWork is needed.
    public Task SaveChangesAsync(CancellationToken cancellationToken = default)
        => DbContext.SaveChangesAsync(cancellationToken);
}
