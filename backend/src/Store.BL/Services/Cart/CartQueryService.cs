using Store.BL.Domain;
using Store.BL.Dtos.Cart;
using Store.BL.Dtos.Catalog;
using Store.BL.Services.Catalog;
using Store.DAL.Repositories;

namespace Store.BL.Services.Cart;

/// <summary>
/// הבעלים של הסל: משתמש מחובר (UserId), או אורח לפי הטוקן מהעוגייה. שניהם null = אין סל עדיין.
/// MergedJustNow = בבקשה הזו סל האורח אוחד לסל של החשבון שכבר היו בו פריטים, ולכן הסל שונה ממה שהלקוח ראה.
/// </summary>
public sealed record CartOwner(int? UserId, Guid? GuestToken, bool MergedJustNow = false);

/// <summary>קריאת הסל עם מחירים שמחושבים בשרת בכל קריאה (R4).</summary>
public interface ICartQueryService
{
    /// <summary>הסל של הלקוח עם המחירים העדכניים. סל ריק כשאין לו סל.</summary>
    Task<CartDto> GetAsync(CartOwner owner, CancellationToken ct);
}

/// <summary>מימוש מעל ה-Repository ועץ הקטגוריות מה-Cache (לבדיקה שהמוצר עדיין מוצג).</summary>
public sealed class CartQueryService(ICartRepository carts, ICatalogQueryService catalog) : ICartQueryService
{
    /// <summary>ארבע שאילתות לכל היותר: השורות, הווריאציות (מפוצל), הקופון, והעץ מה-Cache.</summary>
    public async Task<CartDto> GetAsync(CartOwner owner, CancellationToken ct)
    {
        var items = await carts.GetItemsAsync(owner.UserId, owner.GuestToken, ct);
        if (items.Count == 0)
        {
            return CartPricing.Price([], new Dictionary<int, CartVariantRow>(), new HashSet<int>());
        }

        var variants = await carts.GetVariantsAsync(items.Select(i => i.VariantId).Distinct().ToList(), ct);
        var tree = await catalog.GetCategoryTreeAsync(ct);
        var coupon = await carts.GetCouponAsync(owner.UserId, owner.GuestToken, ct);
        return CartPricing.Price(items, variants.ToDictionary(v => v.VariantId), Flatten(tree).Select(n => n.Id).ToHashSet(),
            coupon is null ? null : new CartCoupon(coupon, CategoryScope(tree, coupon.CategoryId), DateTime.UtcNow));
    }

    /// <summary>מזהי כל הקטגוריות המוצגות, מהעץ שב-Cache (אותו כלל נראות כמו ברשימת המוצרים).</summary>
    internal static async Task<IReadOnlySet<int>> VisibleCategoryIdsAsync(ICatalogQueryService catalog, CancellationToken ct) =>
        Flatten(await catalog.GetCategoryTreeAsync(ct)).Select(n => n.Id).ToHashSet();

    /// <summary>
    /// הקטגוריות שקופון חל עליהן: הקטגוריה וכל תתי-הקטגוריות המוצגות שלה. null = קופון לכל החנות; קבוצה ריקה = הקטגוריה
    /// לא מוצגת באתר, ולכן אין מוצר שהוא חל עליו.
    /// </summary>
    private static IReadOnlySet<int>? CategoryScope(IReadOnlyList<CategoryTreeDto> tree, int? categoryId)
    {
        if (categoryId is not { } id)
        {
            return null;
        }

        var node = Flatten(tree).FirstOrDefault(n => n.Id == id);
        return node is null ? new HashSet<int>() : Flatten([node]).Select(n => n.Id).ToHashSet();
    }

    /// <summary>כל הצמתים בעץ, כל צומת לפני תתי-הקטגוריות שלו.</summary>
    private static IEnumerable<CategoryTreeDto> Flatten(IEnumerable<CategoryTreeDto> nodes) =>
        nodes.SelectMany(n => Flatten(n.Children).Prepend(n));
}
