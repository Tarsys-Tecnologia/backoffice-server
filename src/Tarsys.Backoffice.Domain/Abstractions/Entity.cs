namespace Tarsys.Backoffice.Domain.Abstractions;

/// <summary>Entidade com identidade por <see cref="Id"/> (UUID v7, ordenável).</summary>
public abstract class Entity
{
    protected Entity() => Id = Guid.CreateVersion7();

    protected Entity(Guid id) => Id = id;

    public Guid Id { get; protected set; }
}
