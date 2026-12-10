using System.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Loom.Data;
using Loom.Models;

namespace Loom.Controllers;

public class HomeController : Controller
{
    private const int PageSize = 8;
    private readonly ApplicationDbContext _db;

    public HomeController(ApplicationDbContext db)
    {
        _db = db;
    }

    public async Task<IActionResult> Index(
        string? search,
        string? size,
        string? gender,
        string? category,
        bool inStockOnly = false,
        string sort = "featured",
        int page = 1,
        bool catalog = false)
    {
        search = search?.Trim();
        size = size?.Trim();
        gender = gender?.Trim().ToLowerInvariant();
        category = category?.Trim().ToLowerInvariant();
        sort = string.IsNullOrWhiteSpace(sort) ? "featured" : sort.Trim().ToLowerInvariant();
        if (page < 1 || search?.Length > 120 || size?.Length > 32 ||
            sort is not ("featured" or "price-asc" or "price-desc" or "rating") ||
            gender is not (null or "" or "men" or "women") ||
            category is not (null or "" or "outerwear" or "jeans" or "trousers" or "hoodies" or "tops" or "knitwear" or "shirts" or "underwear" or "socks"))
        {
            return BadRequest();
        }

        var showProducts = catalog || !string.IsNullOrEmpty(category) ||
            !string.IsNullOrEmpty(search) || !string.IsNullOrEmpty(size) ||
            inStockOnly || sort != "featured" || page != 1;
        if (!showProducts)
            return View(new CatalogViewModel { Gender = gender ?? "" });

        var query = _db.Products
            .AsNoTracking()
            .AsQueryable();

        if (!string.IsNullOrEmpty(size))
        {
            var selectedSize = size.ToUpperInvariant();
            query = query.Where(product => product.Variants.Any(variant =>
                variant.IsActive && variant.Size.ToUpper() == selectedSize &&
                (!inStockOnly || variant.Stock > 0)));
        }
        else if (inStockOnly)
        {
            query = query.Where(product =>
                product.Variants.Any(variant => variant.IsActive && variant.Stock > 0));
        }

        var products = await query
            .Include(product => product.Variants.Where(variant => variant.IsActive))
            .Include(product => product.SizeGuides)
            .ToListAsync();
        if (!string.IsNullOrEmpty(search))
        {
            products = products
                .Where(product =>
                    product.Name.Contains(search, StringComparison.OrdinalIgnoreCase) ||
                    product.Description?.Contains(search, StringComparison.OrdinalIgnoreCase) == true)
                .ToList();
        }

        if (!string.IsNullOrEmpty(category))
        {
            var terms = category switch
            {
                "outerwear" => new[] { "куртк", "пальто", "пухов", "ветров", "coat", "jacket" },
                "jeans" => new[] { "джинс", "jeans" },
                "trousers" => new[] { "брюк", "штан", "trouser", "pants" },
                "hoodies" => new[] { "худи", "свитшот", "толстов", "hoodie", "sweatshirt" },
                "tops" => new[] { "футбол", "лонгслив", "tee", "t-shirt", "longsleeve" },
                "knitwear" => new[] { "свитер", "джемпер", "кардиган", "knit", "sweater" },
                "shirts" => new[] { "рубаш", "shirt" },
                "underwear" => new[] { "бель", "трус", "боксёр", "underwear" },
                "socks" => new[] { "носк", "sock" },
                _ => Array.Empty<string>()
            };
            products = products.Where(product => terms.Any(term =>
                product.Name.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                product.Description?.Contains(term, StringComparison.OrdinalIgnoreCase) == true)).ToList();
        }

        products = sort switch
        {
            "price-asc" => products.OrderBy(product => product.Price).ThenBy(product => product.Id).ToList(),
            "price-desc" => products.OrderByDescending(product => product.Price).ThenBy(product => product.Id).ToList(),
            "rating" => products.OrderByDescending(product => product.Rating).ThenBy(product => product.Id).ToList(),
            _ => products.OrderBy(product => product.Id).ToList()
        };
        var totalPages = (int)Math.Ceiling(products.Count / (double)PageSize);
        page = totalPages == 0 ? 1 : Math.Min(page, totalPages);
        products = products
            .Skip((page - 1) * PageSize)
            .Take(PageSize)
            .ToList();
        var sizes = await _db.ProductVariants
            .AsNoTracking()
            .Where(variant => variant.IsActive)
            .Select(variant => variant.Size)
            .Distinct()
            .OrderBy(value => value)
            .ToListAsync();

        return View(new CatalogViewModel
        {
            Products = products,
            Sizes = sizes,
            Search = search ?? "",
            Gender = gender ?? "",
            Category = category ?? "",
            ShowProducts = true,
            Size = size ?? "",
            Sort = sort,
            InStockOnly = inStockOnly,
            Page = page,
            TotalPages = totalPages
        });
    }

    public IActionResult About() => View();

    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error()
    {
        return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
    }
}
