namespace Loom.Models;

public static class ProductArtwork
{
    public static string? GetIllustration(Product product)
    {
        if (!UsesPlaceholder(product.ImageUrl))
            return null;

        var name = product.Name.Trim().ToLowerInvariant();
        var illustration = name switch
        {
            "джинсы" => "jeans",
            "куртка" => "jacket",
            "футболка" => "tee",
            "свитер" => "sweater",
            _ when name.Contains("пальто") => "coat",
            _ when name.Contains("ветровка") => "windbreaker",
            _ when name.Contains("куртка") => "jacket",
            _ when name.Contains("джинсы") => "jeans",
            _ when name.Contains("брюки") => "trousers",
            _ when name.Contains("худи") => "hoodie",
            _ when name.Contains("свитшот") || name.Contains("толстовка") => "sweatshirt",
            _ when name.Contains("лонгслив") => "longsleeve",
            _ when name.Contains("футболка") => "tee",
            _ when name.Contains("свитер") => "sweater",
            _ when name.Contains("джемпер") => "jumper",
            _ when name.Contains("кардиган") => "cardigan",
            _ when name.Contains("рубашка") => "shirt",
            _ when name.Contains("нижнего белья") => "underwear",
            _ when name.Contains("боксёры") || name.Contains("боксеры") => "boxers",
            _ when name.Contains("носки") => "socks",
            _ => null
        };

        return illustration is null ? null : $"~/images/garments/{illustration}.svg";
    }

    public static bool UsesPlaceholder(string? imageUrl) =>
        string.IsNullOrWhiteSpace(imageUrl) ||
        imageUrl.StartsWith("https://placehold.co/", StringComparison.OrdinalIgnoreCase);
}
