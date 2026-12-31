using Store.DAL.Search;

namespace Store.BL.Domain;

/// <summary>
/// תיקון שגיאות כתיב בסיסיות בחיפוש (F02): כשחיפוש לא מצא כלום, כל מילה שלא מופיעה במילון (המילים משמות המוצרים
/// והקטגוריות המוצגים) מוחלפת במילה הקרובה ביותר, עד שגיאה אחת במילה קצרה ושתיים במילה ארוכה.
/// </summary>
public static class SearchSpelling
{
    /// <summary>מילה קצרה מזה לא מתוקנת (מעט אותיות = יותר מדי מילים קרובות).</summary>
    public const int MinWordLength = 3;

    /// <summary>
    /// החיפוש המתוקן (מילים מנורמלות, מופרדות ברווח), או null כשאין מה לתקן: כל המילים כבר במילון, או שלא נמצאה מילה
    /// קרובה מספיק. במרחק שווה עדיפה מילה שמתחילה באותה אות, ואחריה הקצרה יותר.
    /// </summary>
    public static string? Correct(string? search, IReadOnlyCollection<string> vocabulary)
    {
        var words = SearchTextNormalizer.Words(search);
        if (words.Count == 0 || vocabulary.Count == 0)
        {
            return null;
        }

        var known = vocabulary as ISet<string> ?? vocabulary.ToHashSet(StringComparer.Ordinal);
        var changed = false;
        var corrected = new List<string>(words.Count);
        foreach (var word in words)
        {
            if (word.Length < MinWordLength || known.Contains(word) || word.All(char.IsDigit))
            {
                corrected.Add(word);
                continue;
            }

            var maxDistance = word.Length <= 4 ? 1 : 2;
            var best = vocabulary
                .Where(v => Math.Abs(v.Length - word.Length) <= maxDistance)
                .Select(v => (Word: v, Distance: Distance(word, v, maxDistance)))
                .Where(c => c.Distance <= maxDistance)
                .OrderBy(c => c.Distance)
                .ThenBy(c => c.Word[0] == word[0] ? 0 : 1)
                .ThenBy(c => c.Word.Length)
                .ThenBy(c => c.Word, StringComparer.Ordinal)
                .Select(c => c.Word)
                .FirstOrDefault();

            corrected.Add(best ?? word);
            changed |= best is not null;
        }

        return changed ? string.Join(' ', corrected) : null;
    }

    /// <summary>המילון: כל המילים המנורמלות מהטקסטים, באורך שאפשר לתקן אליו.</summary>
    public static HashSet<string> VocabularyOf(IEnumerable<string> texts) =>
        texts.SelectMany(t => SearchTextNormalizer.Normalize(t).Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .Where(w => w.Length >= MinWordLength && !w.All(char.IsDigit))
            .ToHashSet(StringComparer.Ordinal);

    /// <summary>
    /// מרחק Damerau-Levenshtein (הוספה, מחיקה, החלפה והחלפת שתי אותיות סמוכות). עוצר מוקדם כשהמרחק עובר את max.
    /// </summary>
    public static int Distance(string a, string b, int max = int.MaxValue)
    {
        var d = new int[a.Length + 1, b.Length + 1];
        for (var i = 0; i <= a.Length; i++)
        {
            d[i, 0] = i;
        }

        for (var j = 0; j <= b.Length; j++)
        {
            d[0, j] = j;
        }

        for (var i = 1; i <= a.Length; i++)
        {
            var rowMin = int.MaxValue;
            for (var j = 1; j <= b.Length; j++)
            {
                var cost = a[i - 1] == b[j - 1] ? 0 : 1;
                d[i, j] = Math.Min(Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1), d[i - 1, j - 1] + cost);
                if (i > 1 && j > 1 && a[i - 1] == b[j - 2] && a[i - 2] == b[j - 1])
                {
                    d[i, j] = Math.Min(d[i, j], d[i - 2, j - 2] + 1);
                }

                rowMin = Math.Min(rowMin, d[i, j]);
            }

            if (rowMin > max)
            {
                return rowMin;
            }
        }

        return d[a.Length, b.Length];
    }
}
