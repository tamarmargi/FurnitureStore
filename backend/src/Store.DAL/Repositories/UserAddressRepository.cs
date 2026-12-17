using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Store.DAL.Entities;

namespace Store.DAL.Repositories;

/// <summary>הכתובת השמורה של לקוח, כפי שהיא נקראת לאזור האישי ולקופה.</summary>
public sealed record SavedAddressRow(string City, string Street, string? Floor, bool HasElevator, string? Notes);

/// <summary>הכתובת השמורה של לקוח רשום (F21): אחת למשתמש.</summary>
public interface IUserAddressRepository
{
    /// <summary>הכתובת של המשתמש, או null.</summary>
    Task<SavedAddressRow?> GetAsync(int userId, CancellationToken ct);

    /// <summary>יוצר או מעדכן את הכתובת של המשתמש, ושומר.</summary>
    Task SaveAsync(int userId, SavedAddressRow address, CancellationToken ct);

    /// <summary>מוחק את הכתובת (אם יש).</summary>
    Task DeleteAsync(int userId, CancellationToken ct);
}

/// <summary>מימוש מול AppDbContext.</summary>
public sealed class UserAddressRepository(AppDbContext db) : IUserAddressRepository
{
    /// <summary>לפי המפתח (UserId).</summary>
    public Task<SavedAddressRow?> GetAsync(int userId, CancellationToken ct) =>
        db.UserAddresses.AsNoTracking().Where(a => a.UserId == userId)
            .Select(a => new SavedAddressRow(a.City, a.Street, a.Floor, a.HasElevator, a.Notes))
            .FirstOrDefaultAsync(ct);

    /// <summary>
    /// טוען ומעדכן, או מוסיף. שתי שמירות במקביל של אותו משתמש: השנייה נכשלת במפתח כפול (2601/2627), וה-Execution
    /// Strategy לא מריץ אותה שוב; לכן במקרה כזה רק הכתובת מתנתקת (לא שאר מה שנטען בבקשה), והיא נטענת ומתעדכנת פעם נוספת.
    /// </summary>
    public async Task SaveAsync(int userId, SavedAddressRow address, CancellationToken ct)
    {
        for (var attempt = 1; ; attempt++)
        {
            var entity = await db.UserAddresses.FirstOrDefaultAsync(a => a.UserId == userId, ct);
            if (entity is null)
            {
                entity = new UserAddress { UserId = userId };
                db.UserAddresses.Add(entity);
            }

            entity.City = address.City;
            entity.Street = address.Street;
            entity.Floor = address.Floor;
            entity.HasElevator = address.HasElevator;
            entity.Notes = address.Notes;
            try
            {
                await db.SaveChangesAsync(ct);
                return;
            }
            catch (DbUpdateException ex) when (attempt == 1 && ex.InnerException is SqlException { Number: 2601 or 2627 })
            {
                db.Entry(entity).State = EntityState.Detached;
            }
        }
    }

    /// <summary>פעולה אחת במסד.</summary>
    public Task DeleteAsync(int userId, CancellationToken ct) =>
        db.UserAddresses.Where(a => a.UserId == userId).ExecuteDeleteAsync(ct);
}
