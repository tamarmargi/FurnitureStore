using Microsoft.EntityFrameworkCore;
using Store.DAL.Entities;

namespace Store.DAL.Repositories;

/// <summary>מותג: מזהה ושם.</summary>
public sealed record BrandRow(int Id, string Name);

/// <summary>מאפיין מהספרייה, עם הסוג וערכי הרשימה שלו, כדי לבדוק ולתרגם פרמטרים של סינון.</summary>
public sealed record AttributeLookup(int Id, string Code, AttributeDataType DataType, IReadOnlyCollection<int> OptionIds);

/// <summary>שליפות קטנות שעוזרות לבדוק פרמטרים של הקטלוג: מאפיינים לפי קוד, ומותגים קיימים.</summary>
public interface ICatalogLookupRepository
{
    /// <summary>המאפיינים הפעילים עם הקודים שהתבקשו. קוד שלא קיים פשוט לא יופיע בתוצאה.</summary>
    Task<IReadOnlyList<AttributeLookup>> GetAttributesByCodesAsync(IReadOnlyCollection<string> codes, CancellationToken ct);

    /// <summary>מתוך המזהים שהתבקשו, המותגים שקיימים, עם השם שלהם.</summary>
    Task<IReadOnlyList<BrandRow>> GetBrandsAsync(IReadOnlyCollection<int> ids, CancellationToken ct);

    /// <summary>
    /// המאפיינים שמוצגים כמסננים בקטגוריה. categoryPath הוא הקטגוריה והאבות שלה, מהשורש אליה, כי מאפיינים עוברים בירושה.
    /// </summary>
    Task<IReadOnlyList<FilterAttributeRow>> GetFilterAttributesAsync(IReadOnlyList<int> categoryPath, CancellationToken ct);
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

    /// <summary>
    /// שאילתה אחת לכל השיוכים בשרשרת הקטגוריות, עם הערכים של כל מאפיין. אם מאפיין משויך ליותר מקטגוריה אחת בשרשרת,
    /// קובע השיוך של הקטגוריה הקרובה ביותר (גם אם הוא לא מסנן). הסדר: מאפייני קטגוריות האב קודם, כמו במסך הניהול,
    /// ובתוך כל קטגוריה לפי הסדר שהוגדר בה.
    /// </summary>
    public async Task<IReadOnlyList<FilterAttributeRow>> GetFilterAttributesAsync(IReadOnlyList<int> categoryPath, CancellationToken ct)
    {
        var rows = await db.CategoryAttributes
            .AsNoTracking()
            .Where(ca => ca.Attribute.IsActive && categoryPath.Contains(ca.CategoryId))
            .Select(ca => new
            {
                ca.CategoryId,
                ca.IsFilter,
                Row = new FilterAttributeRow(
                ca.AttributeId,
                ca.Attribute.Code,
                ca.Attribute.Name,
                ca.Attribute.DataType,
                ca.Attribute.Unit,
                ca.SortOrder,
                ca.Attribute.Options
                    .OrderBy(o => o.SortOrder)
                    .ThenBy(o => o.Id)
                    .Select(o => new FilterOptionRow(o.Id, o.Label, o.HexColor, o.SwatchUrl, o.SortOrder))
                    .ToList()),
            })
            .ToListAsync(ct);

        int Depth(int categoryId) => categoryPath.ToList().IndexOf(categoryId);

        return rows
            .GroupBy(r => r.Row.Id)
            .Select(g => g.MaxBy(r => Depth(r.CategoryId))!)
            .Where(r => r.IsFilter)
            .OrderBy(r => Depth(r.CategoryId))
            .ThenBy(r => r.Row.SortOrder)
            .ThenBy(r => r.Row.Id)
            .Select(r => r.Row)
            .ToList();
    }

    /// <summary>מחזיר רק את המותגים שקיימים, עם השם.</summary>
    public async Task<IReadOnlyList<BrandRow>> GetBrandsAsync(IReadOnlyCollection<int> ids, CancellationToken ct)
    {
        return await db.Brands
            .AsNoTracking()
            .Where(b => ids.Contains(b.Id))
            .Select(b => new BrandRow(b.Id, b.Name))
            .ToListAsync(ct);
    }
}
