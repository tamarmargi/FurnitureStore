namespace Store.BL.Domain;

/// <summary>נרמול מספרי טלפון ישראליים, כדי שיישמרו ויחופשו באותה צורה (ספרות בלבד, מתחיל ב-0).</summary>
public static class PhoneNumbers
{
    /// <summary>
    /// מחזיר את הטלפון כספרות בלבד, למשל 0501234567. ממיר קידומת 972+ ל-0. מחזיר null אם זה לא טלפון ישראלי תקין
    /// (9 או 10 ספרות שמתחילות ב-0).
    /// </summary>
    public static string? Normalize(string? phone)
    {
        if (string.IsNullOrWhiteSpace(phone))
        {
            return null;
        }

        var digits = new string(phone.Where(char.IsAsciiDigit).ToArray());
        if (digits.StartsWith("972", StringComparison.Ordinal))
        {
            digits = "0" + digits[3..];
        }

        return digits.Length is 9 or 10 && digits[0] == '0' ? digits : null;
    }
}
