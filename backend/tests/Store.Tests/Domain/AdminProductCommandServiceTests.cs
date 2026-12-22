using System.Data;
using Microsoft.Extensions.Logging.Abstractions;
using Store.BL.Caching;
using Store.BL.Domain;
using Store.BL.Dtos.Admin;
using Store.BL.Dtos.Catalog;
using Store.BL.Dtos.Common;
using Store.BL.Dtos.Products;
using Store.BL.Services.Products;
using Store.BL.Validation;
using Store.DAL.Entities;
using Store.DAL.Repositories;

namespace Store.Tests.Domain;

/// <summary>
/// המסלולים של שמירה שנכשלה בפעולות Bulk על מוצרים (T-41): ניסיון חוזר כשרק וריאציה השתנתה (ואז Busy), שמירה שהמסד דחה
/// (conflict לאותו מוצר בלבד, והשאר ממשיכים), וניקוי ה-Cache רק כשמשהו נשמר.
/// </summary>
public sealed class AdminProductCommandServiceTests
{
    private static readonly byte[] Loaded = [0, 0, 0, 0, 0, 0, 0, 1];

    /// <summary>Repository בזיכרון: Saves = מה שכל שמירה מחזירה, לפי הסדר (אחרי שנגמרים: Saved).</summary>
    private sealed class FakeRepository : IAdminProductRepository
    {
        public Queue<ProductSaveResult> Saves { get; } = new();
        public int SaveCalls { get; private set; }

        public Task<Page<AdminProductListRow>> QueryAsync(AdminProductFilter filter, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<Product?> FindForUpdateAsync(int id, CancellationToken ct) => Task.FromResult<Product?>(new Product
        {
            Id = id, Status = ProductStatus.Published, RowVersion = Loaded,
            Variants = [new ProductVariant { Price = 1000 }],
        });

        public Task<Product?> FindForDeleteAsync(int id, CancellationToken ct) => FindForUpdateAsync(id, ct);

        public Task<(ProductStatus Status, byte[] RowVersion)?> GetStateAsync(int id, CancellationToken ct) =>
            Task.FromResult<(ProductStatus, byte[])?>((ProductStatus.Published, Loaded));

        public Task DetachForDeleteAsync(int productId, CancellationToken ct) => Task.CompletedTask;
        public void Remove(Product product) { }
        public Task AddRedirectAsync(string oldPath, string newPath, DateTime nowUtc, CancellationToken ct,
            bool takeOverNewPath = true) => Task.CompletedTask;
        public Task<IReadOnlyList<string>> FindRedirectedSlugsStartingWithAsync(string prefix, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<ProductSaveResult> TrySaveChangesAsync(CancellationToken ct)
        {
            SaveCalls++;
            return Task.FromResult(Saves.TryDequeue(out var next) ? next : ProductSaveResult.Saved);
        }

        public void ClearTracking() { }

        public Task<Product?> FindForEditAsync(int id, bool tracking, CancellationToken ct) => throw new NotSupportedException();
        public void Add(Product product) => throw new NotSupportedException();
        public Task<IReadOnlyList<string>> FindTakenSkusAsync(IReadOnlyCollection<string> skus, int? exceptProductId,
            CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<string>> FindSlugsStartingWithAsync(string prefix, int? exceptProductId, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<IReadOnlyList<int>> FindExistingIdsAsync(IReadOnlyCollection<int> ids, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<bool> BrandExistsAsync(int brandId, CancellationToken ct) => throw new NotSupportedException();
        public Task DetachVariantsAsync(IReadOnlyCollection<int> variantIds, CancellationToken ct) => throw new NotSupportedException();
        public Task RemoveRedirectsFromAsync(string path, CancellationToken ct) => throw new NotSupportedException();
        public Task<ProductSaveResult> TrySaveInTransactionAsync(CancellationToken ct) => throw new NotSupportedException();
    }

    /// <summary>יומן בזיכרון: הרשומות שנוספו.</summary>
    private sealed class FakeChangeLog : IAdminChangeLogRepository
    {
        public List<AdminChangeLog> Added { get; } = [];
        public void Add(AdminChangeLog entry) => Added.Add(entry);
        public Task<IReadOnlyList<AdminChangeLog>> ListAsync(string entityType, int entityId, DateTime sinceUtc, int take,
            CancellationToken ct) => throw new NotSupportedException();
        public Task<AdminChangeLog?> GetAsync(string entityType, int entityId, long id, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<int> PurgeAsync(DateTime beforeUtc, CancellationToken ct) => throw new NotSupportedException();
        public Task<Page<ChangeLogRow>> QueryAsync(ChangeLogFilter filter, CancellationToken ct) => throw new NotSupportedException();
        public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
    }

    /// <summary>עץ קטגוריות ריק.</summary>
    private sealed class EmptyCategories : IAdminCategoryRepository
    {
        public Task<IReadOnlyList<AdminCategoryRow>> ListAsync(CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<AdminCategoryRow>>([]);
        public Task<Category?> GetAsync(int id, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<Category>> LoadAllForUpdateAsync(CancellationToken ct) => throw new NotSupportedException();
        public Task<(int Products, int Coupons)> CountReferencesAsync(int categoryId, CancellationToken ct) => throw new NotSupportedException();
        public void Add(Category category) => throw new NotSupportedException();
        public Task MoveReferencesAsync(int fromId, int toId, CancellationToken ct) => throw new NotSupportedException();
        public void Remove(Category category) => throw new NotSupportedException();
        public Task AddRedirectsAsync(IReadOnlyDictionary<string, string> oldToNew, DateTime nowUtc, CancellationToken ct) => throw new NotSupportedException();
        public Task RemoveRedirectsFromAsync(string path, CancellationToken ct) => throw new NotSupportedException();
        public Task<bool> TrySaveChangesAsync(CancellationToken ct) => throw new NotSupportedException();
        public void ClearTracking() { }
    }

    /// <summary>מריץ את העבודה ישירות.</summary>
    private sealed class DirectRunner : ITransactionRunner
    {
        public Task<T> RunAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken ct) => work(ct);
        public Task<T> RunAsync<T>(Func<CancellationToken, Task<T>> work, IsolationLevel isolation, CancellationToken ct) => work(ct);
        public void ClearTracking() { }
    }

    /// <summary>סופר ניקויים של שני ה-Caches.</summary>
    private sealed class Caches : ICatalogCache, IDashboardCache
    {
        public int Invalidations { get; private set; }
        /// <summary>טוען תמיד (בלי Cache).</summary>
        public Task<IReadOnlyList<ProductCardDto>> GetWeeklyDealsAsync(
            Func<CancellationToken, Task<IReadOnlyList<ProductCardDto>>> load, CancellationToken ct) => load(ct);

        public Task<IReadOnlyList<CategoryTreeDto>> GetCategoryTreeAsync(
            Func<CancellationToken, Task<IReadOnlyList<CategoryTreeDto>>> load, CancellationToken ct) => load(ct);

        public Task<IReadOnlyList<SitemapEntryDto>> GetSitemapAsync(
            Func<CancellationToken, Task<IReadOnlyList<SitemapEntryDto>>> load, CancellationToken ct) => load(ct);
        public Task<DashboardStatsDto> GetAsync(Func<CancellationToken, Task<DashboardStatsDto>> load, CancellationToken ct) => load(ct);
        public void Invalidate() => Invalidations++;
    }

    private readonly FakeRepository _repository = new();
    private readonly FakeChangeLog _changeLog = new();
    private readonly Caches _caches = new();

    /// <summary>השירות עם ה-Validator האמיתי.</summary>
    private AdminProductCommandService Service() => new(_repository, _changeLog, new EmptyCategories(), new DirectRunner(), _caches, _caches,
        new BulkProductActionRequestValidator(), NullLogger<AdminProductCommandService>.Instance);

    /// <summary>הסתרה של המוצרים 1 ו-2.</summary>
    private static BulkProductActionRequest Hide() => new(BulkProductActions.Hide,
        [new BulkProductItem(1, RowVersions.Encode(Loaded)), new BulkProductItem(2, RowVersions.Encode(Loaded))], null, null);

    /// <summary>וריאציה שהשתנתה פעם אחת: הניסיון השני מצליח.</summary>
    [Fact]
    public async Task VariantChangedOnce_RetriesAndUpdates()
    {
        _repository.Saves.Enqueue(ProductSaveResult.Concurrency);

        var result = await Service().BulkAsync(Hide() with { Items = [Hide().Items![0]] }, "admin", CancellationToken.None);

        Assert.Equal(BulkItemResults.Updated, Assert.Single(result.Results).Result);
        Assert.Equal(2, _repository.SaveCalls);
    }

    /// <summary>וריאציה שהשתנתה שלוש פעמים: conflict עם "אפשר לנסות שוב", בלי ניקוי Cache.</summary>
    [Fact]
    public async Task VariantKeepsChanging_ReturnsBusy()
    {
        for (var i = 0; i < 3; i++)
        {
            _repository.Saves.Enqueue(ProductSaveResult.Concurrency);
        }

        var result = await Service().BulkAsync(Hide() with { Items = [Hide().Items![0]] }, "admin", CancellationToken.None);

        var item = Assert.Single(result.Results);
        Assert.Equal(BulkItemResults.Conflict, item.Result);
        Assert.Contains("לנסות שוב", item.Error);
        Assert.Equal(0, _caches.Invalidations);
    }

    /// <summary>המסד דחה את השמירה של מוצר אחד: conflict לו בלבד, המוצר הבא נשמר, וה-Cache מתנקה.</summary>
    [Fact]
    public async Task RejectedSave_FailsOnlyThatItem()
    {
        _repository.Saves.Enqueue(ProductSaveResult.Rejected);

        var result = await Service().BulkAsync(Hide(), "admin", CancellationToken.None);

        Assert.Equal([BulkItemResults.Conflict, BulkItemResults.Updated], result.Results.Select(r => r.Result));
        Assert.Equal((1, 1), (result.Updated, result.Failed));
        Assert.True(_caches.Invalidations > 0);
    }
}
