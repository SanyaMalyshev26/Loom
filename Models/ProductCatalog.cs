namespace Loom.Models;

public static class ProductCatalog
{
    public static readonly (string Code, string Name)[] Categories =
    [
        ("outerwear", "Верхняя одежда"), ("jeans", "Джинсы"),
        ("trousers", "Брюки"), ("hoodies", "Худи и свитшоты"),
        ("tops", "Футболки и лонгсливы"), ("knitwear", "Свитеры и джемперы"),
        ("shirts", "Рубашки"), ("underwear", "Нижнее бельё"), ("socks", "Носки")
    ];

    public static readonly (string Code, string Name)[] Collections =
    [
        ("men", "Мужская"), ("women", "Женская"), ("unisex", "Унисекс")
    ];
}
