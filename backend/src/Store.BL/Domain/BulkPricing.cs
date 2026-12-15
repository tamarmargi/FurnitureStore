namespace Store.BL.Domain;

/// <summary>
/// חישובי המחיר של פעולות Bulk על מוצרים (D38). כל מחיר מעוגל לשקל שלם (חצי שקל ומעלה כלפי מעלה), כי מחירי החנות
/// בשקלים שלמים.
/// </summary>
public static class BulkPricing
{
    /// <summary>מחיר אחרי שינוי באחוזים (‎+10 = העלאה של 10%), לפחות שקל אחד. מחיר 0 נשאר 0.</summary>
    public static decimal ChangePrice(decimal price, decimal percent) =>
        price == 0 ? 0 : Math.Max(1m, Round(price * (1 + percent / 100m)));

    /// <summary>
    /// תוספת מחיר (ידיות, רגליים) אחרי שינוי באחוזים. הסימן נשמר: תוספת שלילית ("בלי ידיות", ‎-100) גדלה ומתכווצת באותו
    /// אחוז, ו-0 נשאר 0.
    /// </summary>
    public static decimal ChangeDelta(decimal delta, decimal percent) => Round(delta * (1 + percent / 100m));

    /// <summary>מחיר מבצע לפי אחוז הנחה, או null כשאחרי העיגול הוא לא נמוך מהמחיר (מחיר זעיר).</summary>
    public static decimal? SalePrice(decimal price, decimal discountPercent)
    {
        var sale = Math.Max(1m, Round(price * (1 - discountPercent / 100m)));
        return sale < price ? sale : null;
    }

    /// <summary>עיגול לשקל שלם.</summary>
    private static decimal Round(decimal value) => Math.Round(value, 0, MidpointRounding.AwayFromZero);
}
