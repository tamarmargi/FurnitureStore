using FluentValidation;
using Store.BL.Dtos.Common;
using Store.BL.Validation;
using ValidationException = Store.BL.Exceptions.ValidationException;

namespace Store.Tests.Validation;

public sealed class PagedQueryValidatorTests
{
    /// <summary>בקשת רשימה לדוגמה, רק לבדיקה.</summary>
    private sealed class SampleQuery : PagedQuery;

    /// <summary>Validator לדוגמה עם עד 48 פריטים בעמוד, כמו בקטלוג.</summary>
    private sealed class SampleQueryValidator() : PagedQueryValidator<SampleQuery>(maxPageSize: 48);

    private readonly IValidator<SampleQuery> _validator = new SampleQueryValidator();

    /// <summary>ברירת המחדל (עמוד 1, 16 פריטים) תקינה.</summary>
    [Fact]
    public async Task Defaults_AreValid()
    {
        await _validator.EnsureValidAsync(new SampleQuery(), CancellationToken.None);
    }

    /// <summary>גודל עמוד מעל המקסימום, למשל 500, נדחה עם שגיאה בשדה PageSize.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(49)]
    [InlineData(500)]
    public async Task PageSizeOutOfRange_Throws(int pageSize)
    {
        var ex = await Assert.ThrowsAsync<ValidationException>(() =>
            _validator.EnsureValidAsync(new SampleQuery { PageSize = pageSize }, CancellationToken.None));

        Assert.True(ex.Errors.ContainsKey(nameof(PagedQuery.PageSize)));
    }

    /// <summary>עמוד 0, שלילי, או גדול מדי (שהיה גורם לגלישה של Skip) נדחה.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(PagedQuery.MaxPage + 1)]
    [InlineData(200_000_000)]
    public async Task PageBelowOne_Throws(int page)
    {
        var ex = await Assert.ThrowsAsync<ValidationException>(() =>
            _validator.EnsureValidAsync(new SampleQuery { Page = page }, CancellationToken.None));

        Assert.True(ex.Errors.ContainsKey(nameof(PagedQuery.Page)));
    }

    /// <summary>Skip מחושב לפי העמוד והגודל, ו-HasMore נכון בעמוד האחרון.</summary>
    [Fact]
    public void SkipAndHasMore_AreComputedCorrectly()
    {
        var query = new SampleQuery { Page = 3, PageSize = 16 };

        Assert.Equal(32, query.Skip);
        Assert.True(new PagedResult<int>([], 3, 16, 49).HasMore);
        Assert.False(new PagedResult<int>([], 4, 16, 49).HasMore);
    }
}
