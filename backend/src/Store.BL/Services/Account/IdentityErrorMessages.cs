using Microsoft.AspNetCore.Identity;

namespace Store.BL.Services.Account;

/// <summary>הודעות בעברית לשגיאות של Identity שהלקוח יכול לראות. השגיאות מגיעות באנגלית כברירת מחדל.</summary>
public static class IdentityErrorMessages
{
    /// <summary>מחזיר הודעה בעברית לפי קוד השגיאה, או הודעה כללית לקוד לא מוכר.</summary>
    public static string ToHebrew(IdentityError error) => error.Code switch
    {
        "PasswordTooShort" => "הסיסמה קצרה מדי.",
        "PasswordRequiresDigit" => "הסיסמה חייבת להכיל לפחות ספרה אחת.",
        "PasswordRequiresUniqueChars" => "הסיסמה חייבת להכיל יותר תווים שונים.",
        "PasswordRequiresNonAlphanumeric" or "PasswordRequiresUpper" or "PasswordRequiresLower" => "הסיסמה אינה עומדת בדרישות.",
        "InvalidEmail" => "כתובת המייל אינה תקינה.",
        "InvalidUserName" => "כתובת המייל מכילה תווים לא נתמכים.",
        _ => "הפעולה נכשלה. נסו שוב.",
    };
}
