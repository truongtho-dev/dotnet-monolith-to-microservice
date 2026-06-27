namespace PDX.Core.Ddd;

// Generic repository abstraction shared by all services. Constrained to AggregateRoot — only aggregate
// roots are persistence boundaries (child entities are reached through their root). Specific
// repositories extend it with their own query methods; common CRUD lives here.
public interface IRepository<T> where T : AggregateRoot
{
    Task<T?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);
    Task AddAsync(T entity, CancellationToken cancellationToken = default);
    void Remove(T entity);
    IQueryable<T> Query();

    // The repository is the unit-of-work boundary: commits all tracked changes (which triggers the
    // DbContext's domain-event dispatch + publish-after-commit). No separate IUnitOfWork.
    Task SaveChangesAsync(CancellationToken cancellationToken = default);
}
