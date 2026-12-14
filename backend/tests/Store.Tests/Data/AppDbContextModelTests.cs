using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Store.DAL;
using Store.DAL.Entities;

namespace Store.Tests.Data;

/// <summary>בדיקות על מודל ה-EF, בלי מסד נתונים: שומרות על כללי הפרויקט כשמוסיפים ישויות חדשות.</summary>
public sealed class AppDbContextModelTests
{
    private static readonly IModel Model = CreateModel();

    /// <summary>בונה את המודל מול ספק SQL Server בלי להתחבר בפועל.</summary>
    private static IModel CreateModel()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer("Server=unused;Database=unused")
            .Options;
        using var context = new AppDbContext(options);
        return context.Model;
    }

    /// <summary>כל שדה RowVersion מוגדר כ-rowversion ו-Concurrency Token, אחרת עדכון מתחרה ידרוס נתונים בשקט.</summary>
    [Fact]
    public void EveryRowVersion_IsConcurrencyToken()
    {
        var rowVersions = Model.GetEntityTypes()
            .Select(e => e.FindProperty("RowVersion"))
            .OfType<IProperty>()
            .ToList();

        Assert.NotEmpty(rowVersions);
        Assert.All(rowVersions, p =>
        {
            Assert.True(p.IsConcurrencyToken, $"{p.DeclaringType.DisplayName()}.RowVersion");
            Assert.Equal(ValueGenerated.OnAddOrUpdate, p.ValueGenerated);
        });
    }

    /// <summary>הישויות שהמנהלת עורכת במקביל מוגנות ב-RowVersion (R6).</summary>
    [Theory]
    [InlineData(typeof(Product))]
    [InlineData(typeof(ProductVariant))]
    [InlineData(typeof(Category))]
    [InlineData(typeof(Order))]
    [InlineData(typeof(Coupon))]
    [InlineData(typeof(Lead))]
    [InlineData(typeof(PaymentTransaction))]
    public void EditableEntities_HaveRowVersion(Type entityType)
    {
        var property = Model.FindEntityType(entityType)?.FindProperty("RowVersion");

        Assert.NotNull(property);
        Assert.True(property.IsConcurrencyToken);
    }

    /// <summary>לכל תאריך יש ממיר UTC, כדי שתאריכים יחזרו מהמסד עם Kind=Utc (כלל ניידות 1).</summary>
    [Fact]
    public void EveryDateTime_HasUtcConverter()
    {
        var dates = Model.GetEntityTypes()
            .Where(e => e.ClrType.Namespace == typeof(Product).Namespace)
            .SelectMany(e => e.GetProperties())
            .Where(p => p.ClrType == typeof(DateTime) || p.ClrType == typeof(DateTime?))
            .ToList();

        Assert.NotEmpty(dates);
        Assert.All(dates, p => Assert.NotNull(p.GetValueConverter()));
    }

    /// <summary>סטטוסים נשמרים כטקסט, כך שהוספת ערך ל-Enum לא משנה את המשמעות של נתונים קיימים.</summary>
    [Fact]
    public void StatusEnums_AreStoredAsText()
    {
        var status = Model.FindEntityType(typeof(Order))!.FindProperty(nameof(Order.Status))!;

        Assert.Equal(typeof(string), status.GetProviderClrType());
        Assert.Equal(30, status.GetMaxLength());
    }

    /// <summary>מחירים נשמרים כ-decimal(10,2), בלי עיגול לא צפוי.</summary>
    [Fact]
    public void Prices_AreDecimal10_2()
    {
        var price = Model.FindEntityType(typeof(ProductVariant))!.FindProperty(nameof(ProductVariant.Price))!;

        Assert.Equal(10, price.GetPrecision());
        Assert.Equal(2, price.GetScale());
    }

    /// <summary>מספר ההזמנה מגיע מ-Sequence במסד, לא מהקוד.</summary>
    [Fact]
    public void OrderNumber_UsesSequence()
    {
        Assert.NotNull(Model.FindSequence(AppDbContext.OrderNumberSequence));
    }
}
