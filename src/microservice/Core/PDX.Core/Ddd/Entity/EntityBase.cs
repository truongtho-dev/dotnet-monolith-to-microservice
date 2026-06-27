namespace PDX.Core.Ddd;

public abstract class EntityBase
{
    public Guid Id { get; protected set; }

    protected EntityBase() => Id = Guid.NewGuid();

    protected EntityBase(Guid id) => Id = id;
}
