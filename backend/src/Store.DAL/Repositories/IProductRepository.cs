namespace Store.DAL.Repositories;

/// <summary>שליפות מוצרים לאתר.</summary>
public interface IProductRepository
{
    /// <summary>עמוד אחד של כרטיסי מוצר לפי הסינון והמיון, וספירה כוללת. הכול רץ במסד.</summary>
    Task<Page<ProductCardRow>> QueryCardsAsync(ProductFilter filter, CancellationToken ct);
}
