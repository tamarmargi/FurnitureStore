namespace Store.DAL.Repositories;

/// <summary>שליפות מוצרים לאתר.</summary>
public interface IProductRepository
{
    /// <summary>עמוד אחד של כרטיסי מוצר לפי הסינון והמיון, וספירה כוללת. הכול רץ במסד.</summary>
    Task<Page<ProductCardRow>> QueryCardsAsync(ProductFilter filter, CancellationToken ct);

    /// <summary>ספירות הסינון (Facets) וטווח המחיר עבור אותו סינון, למאפיינים שהתבקשו.</summary>
    Task<ProductFacets> GetFacetsAsync(ProductFilter filter, IReadOnlyCollection<FacetAttribute> attributes, CancellationToken ct);
}
