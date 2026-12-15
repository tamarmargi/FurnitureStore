using Store.BL.Domain;
using Store.BL.Dtos.Attributes;
using Store.DAL.Entities;
using Store.DAL.Repositories;

namespace Store.BL.Services.Attributes;

/// <summary>
/// קריאת ספריית המאפיינים בממשק הניהול (F03, F07, F27): הרשימה, מאפיין לעריכה, המאפיינים של קטגוריה (עם ירושה), והשדות
/// של טופס המוצר. תמיד מהמסד, בלי Cache.
/// </summary>
public interface IAttributeQueryService
{
    /// <summary>כל המאפיינים לפי שם, עם ספירות שימוש.</summary>
    Task<IReadOnlyList<AdminAttributeListItemDto>> ListAsync(CancellationToken ct);

    /// <summary>מאפיין עם הערכים והקטגוריות שלו, או null.</summary>
    Task<AdminAttributeDto?> GetAsync(int id, CancellationToken ct);

    /// <summary>המאפיינים של קטגוריה: עוברים בירושה מהאבות, ושלה. null כשאין קטגוריה כזו.</summary>
    Task<CategoryAttributesDto?> GetCategoryAttributesAsync(int categoryId, CancellationToken ct);

    /// <summary>השדות של טופס המוצר לפי הקטגוריות שלו (הראשונה = הראשית). null כשאחת הקטגוריות לא קיימת.</summary>
    Task<ProductFormDto?> GetProductFormAsync(IReadOnlyList<int> categoryIds, CancellationToken ct);
}

/// <summary>מימוש מעל ה-Repositories של המאפיינים והקטגוריות.</summary>
public sealed class AttributeQueryService(
    IAdminAttributeRepository attributes,
    IAdminCategoryRepository categories) : IAttributeQueryService
{
    /// <summary>מהמסד, עם הספירות.</summary>
    public async Task<IReadOnlyList<AdminAttributeListItemDto>> ListAsync(CancellationToken ct) =>
        (await attributes.ListAsync(ct))
            .Select(a => new AdminAttributeListItemDto(a.Id, a.Code, a.Name, a.DataType.ToString(), a.Unit, a.IsActive,
                a.OptionCount, a.CategoryCount, a.ProductCount, RowVersions.Encode(a.RowVersion)))
            .ToList();

    /// <summary>המאפיין, השימוש בכל ערך, והקטגוריות.</summary>
    public async Task<AdminAttributeDto?> GetAsync(int id, CancellationToken ct)
    {
        var attribute = await attributes.GetAsync(id, ct);
        if (attribute is null)
        {
            return null;
        }

        var optionUsage = await attributes.CountOptionUsageAsync(id, ct);
        var productCount = await attributes.CountProductUsageAsync(id, ct);
        var linked = await attributes.GetCategoriesAsync(id, ct);
        return ToDetails(attribute, optionUsage, productCount, linked);
    }

    /// <summary>
    /// השיוכים של הקטגוריה ושל האבות שלה. כשאותו מאפיין משויך גם לאב קרוב וגם לרחוק (לא אמור לקרות), הקרוב קובע.
    /// </summary>
    public async Task<CategoryAttributesDto?> GetCategoryAttributesAsync(int categoryId, CancellationToken ct)
    {
        var all = await categories.ListAsync(ct);
        var category = all.FirstOrDefault(c => c.Id == categoryId);
        if (category is null)
        {
            return null;
        }

        var tree = new CategoryTree(all.Select(c => (c.Id, c.ParentId, c.Slug)));
        var names = all.ToDictionary(c => c.Id, c => c.Name);
        var chain = tree.SelfAndAncestors(categoryId);
        var bindings = await attributes.GetBindingsAsync(chain.ToList(), ct);

        var own = bindings.Where(b => b.CategoryId == categoryId).Select(b => ToBinding(b, names)).ToList();
        var inherited = ClosestFirst(chain.Skip(1), bindings)
            .Where(b => own.All(o => o.AttributeId != b.AttributeId))
            .Select(b => ToBinding(b, names))
            .ToList();

        return new CategoryAttributesDto(categoryId, inherited, own, RowVersions.Encode(category.RowVersion));
    }

    /// <summary>
    /// לכל קטגוריה לפי הסדר: השיוכים שלה ושל האבות (הקרוב קובע). מאפיין שכבר הגיע מקטגוריה קודמת לא מוחלף. מאפיינים
    /// מוסתרים מגיעים מסומנים (IsActive=false), כדי שהטופס ישמור את הערך במוצרים שכבר יש להם. הסדר: מהשורש אל
    /// הקטגוריה, ובכל רמה לפי הסדר שנקבע.
    /// </summary>
    public async Task<ProductFormDto?> GetProductFormAsync(IReadOnlyList<int> categoryIds, CancellationToken ct)
    {
        var all = await categories.ListAsync(ct);
        if (categoryIds.Any(id => all.All(c => c.Id != id)))
        {
            return null;
        }

        var tree = new CategoryTree(all.Select(c => (c.Id, c.ParentId, c.Slug)));
        var names = all.ToDictionary(c => c.Id, c => c.Name);
        var chains = categoryIds.Distinct().Select(tree.SelfAndAncestors).ToList();
        var bindings = await attributes.GetBindingsAsync(chains.SelectMany(c => c).Distinct().ToList(), ct);

        var fields = new List<CategoryBindingRow>();
        foreach (var chain in chains)
        {
            var closest = ClosestFirst(chain, bindings).ToList();
            foreach (var level in chain.Reverse())
            {
                fields.AddRange(closest.Where(b => b.CategoryId == level && fields.All(f => f.AttributeId != b.AttributeId)));
            }
        }

        var options = (await attributes.GetOptionsAsync(fields.Select(f => f.AttributeId).ToList(), ct))
            .ToLookup(o => o.AttributeId);
        return new ProductFormDto(fields
            .Select(f => new ProductFormAttributeDto(f.AttributeId, f.Code, f.Name, f.DataType.ToString(), f.Unit,
                f.AttributeIsActive, f.IsRequired, f.IsFilter, f.Usage.ToString(), f.ShowInSpecs, f.CategoryId, names[f.CategoryId],
                options[f.AttributeId].Select(o => new ProductFormOptionDto(o.Id, o.Label, o.HexColor, o.SwatchUrl, o.IsActive))
                    .ToList()))
            .ToList());
    }

    /// <summary>המאפיין לעריכה, עם מספר המוצרים לכל ערך.</summary>
    public static AdminAttributeDto ToDetails(CatalogAttribute a, IReadOnlyDictionary<int, int> optionUsage, int productCount,
        IReadOnlyList<AttributeCategoryRow> linked) => new(
        a.Id,
        a.Code,
        a.Name,
        a.DataType.ToString(),
        a.Unit,
        a.IsActive,
        productCount,
        productCount > 0,
        a.Options.OrderBy(o => o.SortOrder).ThenBy(o => o.Id)
            .Select(o => new AdminAttributeOptionDto(o.Id, o.Label, o.HexColor, o.SwatchUrl, o.IsActive,
                optionUsage.GetValueOrDefault(o.Id)))
            .ToList(),
        linked.Select(c => new AttributeCategoryDto(c.CategoryId, c.Name)).ToList(),
        RowVersions.Encode(a.RowVersion));

    /// <summary>לכל מאפיין, השיוך מהקטגוריה הקרובה ביותר ברשימה (הרשימה מהקרוב לרחוק).</summary>
    private static IEnumerable<CategoryBindingRow> ClosestFirst(IEnumerable<int> chain, IReadOnlyList<CategoryBindingRow> bindings)
    {
        var seen = new HashSet<int>();
        foreach (var categoryId in chain)
        {
            foreach (var binding in bindings.Where(b => b.CategoryId == categoryId && seen.Add(b.AttributeId)))
            {
                yield return binding;
            }
        }
    }

    /// <summary>שיוך לתצוגה, עם שם הקטגוריה שהוא מוגדר בה.</summary>
    private static CategoryBindingDto ToBinding(CategoryBindingRow b, IReadOnlyDictionary<int, string> names) => new(
        b.AttributeId, b.Code, b.Name, b.DataType.ToString(), b.Unit, b.AttributeIsActive, b.IsRequired, b.IsFilter,
        b.Usage.ToString(), b.ShowInSpecs, b.CategoryId, names[b.CategoryId]);
}
