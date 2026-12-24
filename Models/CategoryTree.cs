using StockMind.Models.Database;

namespace StockMind.Models;

public static class CategoryTree
{
    public static int[] Descendants(IReadOnlyList<Category> categories, int id)
    {
        var found = new HashSet<int> { id };
        var pending = new Queue<int>();
        pending.Enqueue(id);
        while (pending.TryDequeue(out var parent))
            foreach (var child in categories.Where(c => c.ParentCategoryId == parent))
                if (found.Add(child.CategoryId)) pending.Enqueue(child.CategoryId);
        return found.ToArray();
    }
}
