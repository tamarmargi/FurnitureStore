using System.Text;

namespace Store.BL.Domain;

/// <summary>
/// תעתיק פשוט מעברית לאותיות לטיניות (D39): כתובת URL למוצר מהשם שלו, וקוד קצר לערך של מאפיין במק"ט של וריאציה. בלי
/// ניקוד אי אפשר לדעת את התנועות, ולכן התוצאה היא הצעה שהמנהלת יכולה לתקן.
/// </summary>
public static class Transliteration
{
    /// <summary>האורך המרבי של Slug שנוצר אוטומטית, כדי שיישאר מקום לסיומת (-2) בתוך 200 התווים של העמודה.</summary>
    public const int MaxGeneratedSlugLength = 100;

    /// <summary>
    /// Slug מטקסט: אותיות לטיניות קטנות, ספרות ומקפים בין מילים (למשל "מיטה מרופדת 140" → mita-mrofdt-140). מחרוזת ריקה
    /// כשלא נשאר אף תו מתאים.
    /// </summary>
    public static string ToSlug(string? text)
    {
        var latin = ToLatin(text);
        var words = latin.Split('-', StringSplitOptions.RemoveEmptyEntries);
        var slug = new StringBuilder();
        foreach (var word in words)
        {
            if (slug.Length + word.Length + (slug.Length > 0 ? 1 : 0) > MaxGeneratedSlugLength)
            {
                if (slug.Length == 0)
                {
                    slug.Append(word[..MaxGeneratedSlugLength]);
                }

                break;
            }

            if (slug.Length > 0)
            {
                slug.Append('-');
            }

            slug.Append(word);
        }

        return slug.ToString();
    }

    /// <summary>
    /// קוד קצר לערך במק"ט של וריאציה: אותיות גדולות וספרות בלי מפרידים, עד maxLength תווים (למשל "אפור בהיר" → APORBH,
    /// "90/190" → 90190). מחרוזת ריקה כשלא נשאר אף תו מתאים.
    /// </summary>
    public static string ToCode(string? text, int maxLength = 6)
    {
        var code = ToLatin(text).Replace("-", "").ToUpperInvariant();
        return code.Length > maxLength ? code[..maxLength] : code;
    }

    /// <summary>
    /// כל מילה בתעתיק, ומקף במקום כל רצף של תווים אחרים. אותיות לטיניות וספרות נשארות (באותיות קטנות). ו' ו-י' באמצע
    /// מילה נקראות כתנועה (o, i), ובתחילת מילה או כפולות כעיצור (v, y); ה' בסוף מילה היא a.
    /// </summary>
    private static string ToLatin(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return "";
        }

        var result = new StringBuilder(text.Length * 2);
        var chars = text.Trim().ToLowerInvariant();
        for (var i = 0; i < chars.Length; i++)
        {
            var c = chars[i];
            var atStart = i == 0 || !IsLetter(chars[i - 1]);
            var atEnd = i == chars.Length - 1 || !IsLetter(chars[i + 1]);
            var next = i + 1 < chars.Length ? chars[i + 1] : '\0';

            switch (c)
            {
                case >= 'a' and <= 'z' or >= '0' and <= '9':
                    result.Append(c);
                    break;
                case 'ו' when next == 'ו':
                    result.Append('v');
                    i++;
                    break;
                case 'י' when next == 'י':
                    result.Append('y');
                    i++;
                    break;
                case 'ו':
                    result.Append(atStart ? "v" : "o");
                    break;
                case 'י':
                    result.Append(atStart ? "y" : "i");
                    break;
                case 'ה':
                    result.Append(atEnd && !atStart ? "a" : "h");
                    break;
                case 'פ':
                    result.Append(atStart ? "p" : "f");
                    break;
                default:
                    if (Hebrew.TryGetValue(c, out var latin))
                    {
                        result.Append(latin);
                    }
                    else if (result.Length > 0 && result[^1] != '-')
                    {
                        result.Append('-');
                    }

                    break;
            }
        }

        return result.ToString().Trim('-');
    }

    /// <summary>אות עברית או לטינית, או ספרה: חלק ממילה.</summary>
    private static bool IsLetter(char c) => c is >= 'a' and <= 'z' or >= '0' and <= '9' || Hebrew.ContainsKey(c) || c is 'ו' or 'י' or 'ה' or 'פ';

    /// <summary>שאר האותיות, שהתעתיק שלהן לא תלוי במיקום.</summary>
    private static readonly Dictionary<char, string> Hebrew = new()
    {
        ['א'] = "a", ['ב'] = "b", ['ג'] = "g", ['ד'] = "d", ['ז'] = "z", ['ח'] = "ch", ['ט'] = "t", ['כ'] = "k",
        ['ך'] = "ch", ['ל'] = "l", ['מ'] = "m", ['ם'] = "m", ['נ'] = "n", ['ן'] = "n", ['ס'] = "s", ['ע'] = "a",
        ['ף'] = "f", ['צ'] = "tz", ['ץ'] = "tz", ['ק'] = "k", ['ר'] = "r", ['ש'] = "sh", ['ת'] = "t",
    };
}
