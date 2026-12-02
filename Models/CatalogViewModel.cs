namespace Loom.Models;

public sealed class CatalogViewModel
{
    public IReadOnlyList<Product> Products { get; init; } = Array.Empty<Product>();
    public IReadOnlyList<string> Sizes { get; init; } = Array.Empty<string>();
    public string Search { get; init; } = "";
    public string Gender { get; init; } = "";
    public string Category { get; init; } = "";
    public bool ShowProducts { get; init; }
    public string Size { get; init; } = "";
    public string Sort { get; init; } = "featured";
    public bool InStockOnly { get; init; }
    public int Page { get; init; }
    public int TotalPages { get; init; }
}
