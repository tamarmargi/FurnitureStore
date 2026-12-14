using Store.DAL.Entities;

namespace Store.Tests.Domain;

/// <summary>בדיקות החישוב של שדות המחיר במוצר מתוך הווריאציות (F08, D16, D23).</summary>
public sealed class ProductPriceTests
{
    /// <summary>מוצר לרכישה עם הווריאציות שקיבל, אחרי חישוב השדות.</summary>
    private static Product ProductWith(params ProductVariant[] variants)
    {
        var product = new Product { SaleType = SaleType.Purchase, Variants = [.. variants] };
        product.RecalculateFromVariants();
        return product;
    }

    /// <summary>הדוגמה מהשאלה: המידה הזולה אזלה, ולכן "החל מ" והטווח מתחילים מהמידה שבמלאי.</summary>
    [Fact]
    public void CheapestVariantOutOfStock_IsIgnored()
    {
        var product = ProductWith(
            new ProductVariant { Price = 2090, Stock = 0, IsAvailable = false },
            new ProductVariant { Price = 2890, Stock = 3 },
            new ProductVariant { Price = 3200, Stock = null });

        Assert.Equal(2890, product.EffectiveMinPrice);
        Assert.Equal(2890, product.MinPrice);
        Assert.Equal(3200, product.MaxPrice);
        Assert.True(product.IsInStock);
    }

    /// <summary>וריאציה שהמלאי שלה 0 נחשבת אזלה, גם אם עוד לא סומנה "לא זמינה".</summary>
    [Fact]
    public void ZeroStock_CountsAsUnavailable()
    {
        var product = ProductWith(
            new ProductVariant { Price = 1000, Stock = 0, IsAvailable = true },
            new ProductVariant { Price = 1500, Stock = 1 });

        Assert.Equal(1500, product.EffectiveMinPrice);
    }

    /// <summary>כשהכול אזל, המוצר עדיין מציג מחיר (מכל הווריאציות) ומסומן "אזל מהמלאי".</summary>
    [Fact]
    public void AllVariantsUnavailable_FallsBackToAllPrices()
    {
        var product = ProductWith(
            new ProductVariant { Price = 2090, Stock = 0, IsAvailable = false },
            new ProductVariant { Price = 2890, Stock = 0, IsAvailable = false });

        Assert.Equal(2090, product.EffectiveMinPrice);
        Assert.False(product.IsInStock);
    }

    /// <summary>מחיר מבצע של וריאציה זמינה קובע את המחיר האפקטיבי (D16).</summary>
    [Fact]
    public void SalePriceOfPurchasableVariant_IsEffectivePrice()
    {
        var product = ProductWith(
            new ProductVariant { Price = 3000, SalePrice = 2500, Stock = null },
            new ProductVariant { Price = 2700, Stock = null });

        Assert.Equal(2500, product.EffectiveMinPrice);
        Assert.Equal(2500, product.MinSalePrice);
    }

    /// <summary>
    /// המחיר המקורי בכרטיס הוא של אותה וריאציה שמחיר המבצע שלה מוצג (9,500 → 8,170), גם כשיש וריאציה זולה יותר
    /// במחיר הרגיל שלה (F08).
    /// </summary>
    [Fact]
    public void CompareAtPrice_IsRegularPriceOfCheapestVariant()
    {
        var product = ProductWith(
            new ProductVariant { Price = 9500, SalePrice = 8170, Stock = null },
            new ProductVariant { Price = 8900, Stock = null });

        Assert.Equal(8170, product.EffectiveMinPrice);
        Assert.Equal(9500, product.CompareAtPrice);
    }

    /// <summary>
    /// הווריאציה הזולה בפועל לא במבצע: אין מחיר מקורי בכרטיס, אבל המוצר עדיין במבצע (מבצע על מידה אחרת).
    /// </summary>
    [Fact]
    public void CheapestNotOnSale_HasNoCompareAtPrice()
    {
        var product = ProductWith(
            new ProductVariant { Price = 2000, Stock = null },
            new ProductVariant { Price = 3000, SalePrice = 2600, Stock = null });

        Assert.Equal(2000, product.EffectiveMinPrice);
        Assert.Null(product.CompareAtPrice);
        Assert.Equal(2600, product.MinSalePrice);
    }

    /// <summary>מחיר מבצע שאינו נמוך מהמחיר הרגיל לא נחשב מבצע, והלקוח משלם את המחיר הרגיל.</summary>
    [Theory]
    [InlineData(2000)]
    [InlineData(2400)]
    public void SalePriceNotLower_IsNotASale(int salePrice)
    {
        var product = ProductWith(new ProductVariant { Price = 2000, SalePrice = salePrice, Stock = null });

        Assert.Equal(2000, product.EffectiveMinPrice);
        Assert.Null(product.MinSalePrice);
        Assert.Null(product.CompareAtPrice);
    }

    /// <summary>מוצר "מחיר לפי הצעה" בלי מחירים, גם כשיש לו וריאציות.</summary>
    [Fact]
    public void QuoteProduct_HasNoPrices()
    {
        var product = new Product { SaleType = SaleType.Quote, Variants = [new ProductVariant { Price = 0 }] };

        product.RecalculateFromVariants();

        Assert.Null(product.EffectiveMinPrice);
        Assert.Null(product.MinPrice);
        Assert.Null(product.CompareAtPrice);
    }
}
