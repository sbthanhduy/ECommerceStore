using Core.Entities;

namespace Core.Interfaces;

public interface IUnitOfWork : IDisposable
{
    IGenericRepository<TEntity> Repository<TEntity>() where TEntity : BaseEntity;
    Task<bool> Complete();

    /// <summary>
    /// Saves all changes together with work that runs directly in the database. If one of them fails, neither
    /// is saved. The work can be repeated after a connection problem, so it must only touch the database.
    /// </summary>
    Task Complete(Func<Task> work);
}
