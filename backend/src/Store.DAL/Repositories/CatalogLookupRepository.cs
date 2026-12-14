using Microsoft.EntityFrameworkCore;
using Store.DAL.Entities;

namespace Store.DAL.Repositories;

/// <summary>מאפיין מהספרייה, עם הסוג וערכי הרשימה שלו, כדי לבדוק ולתרגם פרמטרים של סינון.</summary>
public sealed record AttributeLookup(int Id, string Code, AttributeDataType DataType, IReadOnlyCollection<int> OptionIds);

/// <summary>שליפות קטנות שעוזרות לבדוק פרמטרים של הקטלוג: מאפיינים לפי קוד, ומותגים קיימים.</summary>
public interface ICatalogLookupRepository
{
    /// <summary>המאפיינים הפעילים עם הקודים שהתבקשו. קוד שלא קיים פשוט לא יופיע בתוצאה.</summary>
    Task<IReadOnlyList<AttributeLookup>> GetAttributesByCodesAsync(IReadOnlyCollection<string> codes, CancellationToken ct);

    /// <summary>מתוך המזהים שהתבקשו, אלה של מותגים שקיימים.</summary>
    Task<IReadOnlyList<int>> GetExistingBrandIdsAsync(IReadOnlyCollection<int> ids, CancellationToken ct);
}

/// <summary>מימוש מול AppDbContext.</summary>
public sealed class CatalogLookupRepository(AppDbContext db) : ICatalogLookupRepository
{
    /// <summary>שאילתה אחת לכל המאפיינים שהתבקשו, עם מזהי הערכים שלהם.</summary>
    public async Task<IReadOnlyList<AttributeLookup>> GetAttributesByCodesAsync(IReadOnlyCollection<string> codes, CancellationToken ct)
    {
        return await db.Attributes
            .AsNoTracking()
            .Where(a => a.IsActive && codes.Contains(a.Code))
            .Select(a => new AttributeLookup(a.Id, a.Code, a.DataType, a.Options.Select(o => o.Id).ToList()))
            .ToListAsync(ct);
    }

    /// <summary>מחזיר רק את המזהים שקיימים בטבלת המותגים.</summary>
    public async Task<IReadOnlyList<int>> GetExistingBrandIdsAsync(IReadOnlyCollection<int> ids, CancellationToken ct)
    {
        return await db.Brands
            .AsNoTracking()
            .Where(b => ids.Contains(b.Id))
            .Select(b => b.Id)
            .ToListAsync(ct);
    }
}
