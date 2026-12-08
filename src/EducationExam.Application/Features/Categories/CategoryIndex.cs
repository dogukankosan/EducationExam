using EducationExam.Domain.Entities;

namespace EducationExam.Application.Features.Categories;

/// <summary>Immutable in-memory view of the category tree (small table, cached).</summary>
public sealed class CategoryIndex
{
    public const string PathSeparator = " > ";

    private readonly Dictionary<int, Category> _byId;
    private readonly ILookup<int?, Category> _byParent;
    private readonly Dictionary<int, string> _paths = new();

    public CategoryIndex(IEnumerable<Category> categories)
    {
        var list = categories.ToList();
        _byId = list.ToDictionary(c => c.Id);
        _byParent = list.OrderBy(c => c.SortOrder).ThenBy(c => c.Name).ToLookup(c => c.ParentId);
        foreach (var c in list)
            _paths[c.Id] = BuildPath(c);
    }

    public IEnumerable<Category> Roots => _byParent[null];

    public IEnumerable<Category> ChildrenOf(int id) => _byParent[id];

    public bool Exists(int id) => _byId.ContainsKey(id);

    public Category? Get(int id) => _byId.GetValueOrDefault(id);

    public string PathOf(int id) => _paths.GetValueOrDefault(id, "?");

    /// <summary>Active only if the category and all its ancestors are active.</summary>
    public bool IsEffectivelyActive(int id)
    {
        for (var current = Get(id); current is not null; current = current.ParentId is { } p ? Get(p) : null)
        {
            if (!current.IsActive)
                return false;
        }
        return Exists(id);
    }

    public IReadOnlyCollection<int> SelfAndDescendants(int id)
    {
        var result = new List<int>();
        if (!Exists(id))
            return result;

        var stack = new Stack<int>([id]);
        while (stack.Count > 0)
        {
            var current = stack.Pop();
            result.Add(current);
            foreach (var child in ChildrenOf(current))
                stack.Push(child.Id);
        }
        return result;
    }

    /// <summary>Resolves "KPSS > Tarih" (case-insensitive, Turkish culture) to an id.</summary>
    public int? FindByPath(string path)
    {
        var comparer = StringComparer.Create(new System.Globalization.CultureInfo("tr-TR"), ignoreCase: true);
        var parts = path.Split(['>', '/'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        int? parentId = null;
        Category? found = null;
        foreach (var part in parts)
        {
            found = _byParent[parentId].FirstOrDefault(c => comparer.Equals(c.Name, part));
            if (found is null)
                return null;
            parentId = found.Id;
        }
        return found?.Id;
    }

    private string BuildPath(Category c)
    {
        var names = new List<string>();
        var guard = 0;
        for (var current = c; current is not null && guard++ < 20; current = current.ParentId is { } p ? _byId.GetValueOrDefault(p) : null)
            names.Add(current.Name);
        names.Reverse();
        return string.Join(PathSeparator, names);
    }
}
