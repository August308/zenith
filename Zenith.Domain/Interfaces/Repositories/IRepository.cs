using System.Linq.Expressions;
using Zenith.Domain.Common;

namespace Zenith.Domain.Interfaces.Repositories;

/// <summary>
/// Generic Repository Interface — base contract cho tất cả repositories.
/// Application layer chỉ phụ thuộc vào interface này, không biết EF Core tồn tại.
/// </summary>
public interface IRepository<T> where T : BaseEntity
{
    // Queries
    Task<T?> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task<IReadOnlyList<T>> GetAllAsync(CancellationToken ct = default);
    Task<IReadOnlyList<T>> FindAsync(Expression<Func<T, bool>> predicate, CancellationToken ct = default);
    Task<T?> FirstOrDefaultAsync(Expression<Func<T, bool>> predicate, CancellationToken ct = default);
    Task<bool> AnyAsync(Expression<Func<T, bool>> predicate, CancellationToken ct = default);
    Task<int> CountAsync(Expression<Func<T, bool>> predicate, CancellationToken ct = default);

    // Commands
    Task<T> AddAsync(T entity, CancellationToken ct = default);
    Task UpdateAsync(T entity, CancellationToken ct = default);
    Task DeleteAsync(T entity, CancellationToken ct = default);
}
