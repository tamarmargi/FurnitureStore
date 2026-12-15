namespace Store.BL.Domain;

/// <summary>
/// חישובים על עץ הקטגוריות (F27): כתובת, רמה, גובה ותתי-קטגוריות. העץ מוגבל ל-3 רמות, כי ספירת הקטגוריות הראשיות
/// בעמוד המבצעים וב-Facets מניחה את זה.
/// </summary>
public sealed class CategoryTree
{
    public const int MaxLevel = 3;
    public const int MaxSlugLength = 100;
    public const string PathPrefix = "/category/";

    private readonly Dictionary<int, (int? ParentId, string Slug)> _nodes;
    private readonly ILookup<int?, int> _childrenOf;

    /// <summary>בונה את העץ מרשימת הצמתים: מזהה, אב ו-Slug.</summary>
    public CategoryTree(IEnumerable<(int Id, int? ParentId, string Slug)> nodes)
    {
        _nodes = nodes.ToDictionary(n => n.Id, n => (n.ParentId, n.Slug));
        _childrenOf = _nodes.ToLookup(n => n.Value.ParentId, n => n.Key);
    }

    /// <summary>האם יש קטגוריה כזו.</summary>
    public bool Contains(int id) => _nodes.ContainsKey(id);

    /// <summary>תתי-הקטגוריות הישירות (null = הקטגוריות הראשיות).</summary>
    public IEnumerable<int> ChildrenOf(int? id) => _childrenOf[id];

    /// <summary>הכתובת באתר, למשל "living-room/sofas" (כמו ב-CategoryTreeDto.Path).</summary>
    public string PathOf(int id) => string.Join('/', ChainOf(id).AsEnumerable().Reverse().Select(c => _nodes[c].Slug));

    /// <summary>הכתובת המלאה של עמוד הקטגוריה, כפי שנשמרת בטבלת ההפניות.</summary>
    public string UrlOf(int id) => PathPrefix + PathOf(id);

    /// <summary>1 לקטגוריה ראשית, 2 לתת-קטגוריה, 3 לתת-תת-קטגוריה.</summary>
    public int LevelOf(int id) => ChainOf(id).Count;

    /// <summary>הקטגוריה ואחריה האבות שלה, מהקרוב לרחוק (עד השורש).</summary>
    public IReadOnlyList<int> SelfAndAncestors(int id) => ChainOf(id);

    /// <summary>
    /// הקטגוריה ואבותיה עד השורש. נתונים פגומים (מעגל או אב חסר) זורקים InvalidOperationException במקום רקורסיה
    /// אינסופית שהייתה מפילה את התהליך.
    /// </summary>
    private List<int> ChainOf(int id)
    {
        var chain = new List<int> { id };
        for (var parent = _nodes[id].ParentId; parent is { } p; parent = _nodes[p].ParentId)
        {
            if (chain.Contains(p) || !_nodes.ContainsKey(p) || chain.Count > MaxLevel * 2)
            {
                throw new InvalidOperationException($"Category tree is corrupt around category {id}.");
            }

            chain.Add(p);
        }

        return chain;
    }

    /// <summary>כמה רמות יש מהקטגוריה ומטה, כולל היא עצמה (1 לקטגוריה בלי ילדים).</summary>
    public int HeightOf(int id) => HeightOf(id, depth: 1);

    /// <summary>הגובה, עם עצירה כשהעומק חורג בהרבה מ-3 (מעגל בנתונים) במקום רקורסיה אינסופית.</summary>
    private int HeightOf(int id, int depth) =>
        depth > MaxLevel * 2
            ? throw new InvalidOperationException($"Category tree is corrupt around category {id}.")
            : 1 + ChildrenOf(id).Select(c => HeightOf(c, depth + 1)).DefaultIfEmpty(0).Max();

    /// <summary>הקטגוריה וכל מה שמתחתיה. מעגל בנתונים לא גורם ללולאה: כל קטגוריה נספרת פעם אחת.</summary>
    public IEnumerable<int> SubtreeOf(int id)
    {
        var seen = new HashSet<int>();
        var queue = new Queue<int>([id]);
        while (queue.TryDequeue(out var current))
        {
            if (seen.Add(current))
            {
                yield return current;
                foreach (var child in ChildrenOf(current))
                {
                    queue.Enqueue(child);
                }
            }
        }
    }

    /// <summary>האם candidate היא id עצמה או אחת מתתי-הקטגוריות שלה.</summary>
    public bool IsInSubtree(int id, int candidate) => SubtreeOf(id).Contains(candidate);

    /// <summary>האם יש קטגוריה אחרת (לא except) תחת parentId עם אותו Slug.</summary>
    public bool SlugTaken(int? parentId, string slug, int? except = null) =>
        ChildrenOf(parentId).Any(c => c != except && _nodes[c].Slug == slug);

    /// <summary>הכתובות באתר של הקטגוריה וכל מה שמתחתיה, לפי מזהה.</summary>
    public Dictionary<int, string> UrlsOfSubtree(int id) => SubtreeOf(id).ToDictionary(c => c, UrlOf);
}
