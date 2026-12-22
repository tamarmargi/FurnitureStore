using System.Data;
using Microsoft.Extensions.Logging.Abstractions;
using Store.BL.Caching;
using Store.BL.Domain;
using Store.BL.Dtos.Catalog;
using Store.BL.Dtos.Categories;
using Store.BL.Results;
using Store.BL.Services.Categories;
using Store.BL.Validation;
using Store.DAL.Entities;
using Store.DAL.Repositories;

namespace Store.Tests.Domain;

/// <summary>
/// המסלול של שמירה שנכשלה בניהול הקטגוריות (T-43): הטרנזקציה מתבטלת, ה-Cache לא מתנקה, והתוצאה נקבעת לפי המצב
/// במסד אחרי השמירה: 409 כשהקטגוריה השתנתה, 404 כשנמחקה, ו-422 (כתובת תפוסה) כשלא השתנתה.
/// </summary>
public sealed class AdminCategoryCommandServiceTests
{
    private static readonly byte[] Loaded = [0, 0, 0, 0, 0, 0, 0, 1];
    private static readonly byte[] Newer = [0, 0, 0, 0, 0, 0, 0, 2];

    /// <summary>Repository בזיכרון שהשמירה בו תמיד נכשלת. AfterSave = הקטגוריה כפי שתיטען אחרי הכישלון.</summary>
    private sealed class FailingRepository : IAdminCategoryRepository
    {
        public Category? AfterSave { get; set; }
        public int MovedReferences { get; private set; }

        private static Category Original() => new() { Id = 1, Name = "סלון", Slug = "living", RowVersion = Loaded };

        public Task<IReadOnlyList<AdminCategoryRow>> ListAsync(CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<AdminCategoryRow>>(AfterSave is { } c
                ? [new AdminCategoryRow(c.Id, c.ParentId, c.Name, c.Slug, null, true, true, 0, 0, DateTime.UtcNow, c.RowVersion)]
                : []);

        public Task<Category?> GetAsync(int id, CancellationToken ct) => Task.FromResult(AfterSave);
        public Task<IReadOnlyList<Category>> LoadAllForUpdateAsync(CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<Category>>([Original(), new Category { Id = 2, Name = "יעד", Slug = "target", RowVersion = Loaded }]);
        public Task<(int Products, int Coupons)> CountReferencesAsync(int categoryId, CancellationToken ct) => Task.FromResult((3, 0));
        public void Add(Category category) { }
        public Task MoveReferencesAsync(int fromId, int toId, CancellationToken ct)
        {
            MovedReferences++;
            return Task.CompletedTask;
        }

        public void Remove(Category category) { }
        public Task AddRedirectsAsync(IReadOnlyDictionary<string, string> oldToNew, DateTime nowUtc, CancellationToken ct) =>
            Task.CompletedTask;
        public Task RemoveRedirectsFromAsync(string path, CancellationToken ct) => Task.CompletedTask;
        public Task<bool> TrySaveChangesAsync(CancellationToken ct) => Task.FromResult(false);
        public void ClearTracking() { }
    }

    /// <summary>מריץ את העבודה ישירות, ושומר את רמת הבידוד שהתבקשה.</summary>
    private sealed class DirectRunner : ITransactionRunner
    {
        public IsolationLevel? Isolation { get; private set; }

        public void ClearTracking() { }

        public Task<T> RunAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken ct) => work(ct);

        public Task<T> RunAsync<T>(Func<CancellationToken, Task<T>> work, IsolationLevel isolation, CancellationToken ct)
        {
            Isolation = isolation;
            return work(ct);
        }
    }

    /// <summary>סופר כמה פעמים ה-Cache נוקה.</summary>
    private sealed class CountingCache : ICatalogCache
    {
        public int Invalidations { get; private set; }

        /// <summary>טוען תמיד (בלי Cache).</summary>
        public Task<IReadOnlyList<ProductCardDto>> GetWeeklyDealsAsync(
            Func<CancellationToken, Task<IReadOnlyList<ProductCardDto>>> load, CancellationToken ct) => load(ct);

        public Task<IReadOnlyList<CategoryTreeDto>> GetCategoryTreeAsync(
            Func<CancellationToken, Task<IReadOnlyList<CategoryTreeDto>>> load, CancellationToken ct) => load(ct);

        public Task<IReadOnlyList<SitemapEntryDto>> GetSitemapAsync(
            Func<CancellationToken, Task<IReadOnlyList<SitemapEntryDto>>> load, CancellationToken ct) => load(ct);

        public void Invalidate() => Invalidations++;
    }

    private readonly FailingRepository _repository = new();
    private readonly DirectRunner _runner = new();
    private readonly CountingCache _cache = new();

    /// <summary>השירות עם ה-Validators האמיתיים.</summary>
    private AdminCategoryCommandService Service() => new(_repository, _runner, _cache, new SaveCategoryRequestValidator(),
        new ReorderCategoriesRequestValidator(), new FakeChangeRecorder(), NullLogger<AdminCategoryCommandService>.Instance);

    /// <summary>עדכון של הקטגוריה 1 עם ה-RowVersion שנטען.</summary>
    private static SaveCategoryRequest Update() =>
        new(null, "סלון", "living-room", null, null, null, true, true, null, null, null, RowVersions.Encode(Loaded));

    /// <summary>הקטגוריה השתנתה אחרי שנטענה: 409 עם המצב העדכני, בלי ניקוי Cache, בטרנזקציה Serializable.</summary>
    [Fact]
    public async Task Update_SaveFailsAfterChange_ReturnsConflict()
    {
        _repository.AfterSave = new Category { Id = 1, Name = "סלון", Slug = "salon", RowVersion = Newer };

        var result = await Service().UpdateAsync(1, Update(), CancellationToken.None);

        var conflict = Assert.IsType<CategoryResult<AdminCategoryDto>.Conflict>(result);
        Assert.Equal("salon", conflict.Current.Slug);
        Assert.Equal(0, _cache.Invalidations);
        Assert.Equal(IsolationLevel.Serializable, _runner.Isolation);
    }

    /// <summary>הקטגוריה לא השתנתה: השמירה נכשלה כי הכתובת נתפסה באותו רגע (422).</summary>
    [Fact]
    public async Task Update_SaveFailsWithoutChange_ReturnsSlugTaken()
    {
        _repository.AfterSave = new Category { Id = 1, Name = "סלון", Slug = "living", RowVersion = Loaded };

        var result = await Service().UpdateAsync(1, Update(), CancellationToken.None);

        Assert.Equal("Slug", Assert.IsType<CategoryResult<AdminCategoryDto>.Invalid>(result).Field);
        Assert.Equal(0, _cache.Invalidations);
    }

    /// <summary>מחיקה שנכשלה בשמירה אחרי שהמוצרים כבר הועברו: הקטגוריה נמחקה בינתיים = 404, וה-Cache לא מתנקה.</summary>
    [Fact]
    public async Task Delete_SaveFailsAfterMovingProducts_ReportsAndDoesNotInvalidate()
    {
        _repository.AfterSave = null;

        var result = await Service().DeleteAsync(1, RowVersions.Encode(Loaded), targetId: 2, CancellationToken.None);

        Assert.IsType<CategoryResult<AdminCategoryDto>.NotFound>(result);
        Assert.Equal(1, _repository.MovedReferences);
        Assert.Equal(0, _cache.Invalidations);
    }

    /// <summary>מעגל בנתונים (שלא אמור לקרות) זורק חריגה רגילה ולא מפיל את התהליך ברקורסיה אינסופית.</summary>
    [Fact]
    public void CorruptTree_Throws()
    {
        var tree = new CategoryTree([(1, 2, "a"), (2, 1, "b")]);

        Assert.Throws<InvalidOperationException>(() => tree.PathOf(1));
        Assert.Throws<InvalidOperationException>(() => tree.HeightOf(1));
        Assert.Equal([1, 2], tree.SubtreeOf(1).Order());
    }
}
