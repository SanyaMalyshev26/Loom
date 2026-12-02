using Microsoft.EntityFrameworkCore;
using System.Threading.RateLimiting;
using System.Threading.Channels;
using Loom.Data;
using Microsoft.AspNetCore.Identity;
using Loom.Models;
using Loom.Services;
using Loom.Services.Analytics;
using Loom.Services.Images;
using Loom.Services.StockNotifications;

var resetAdminPassword = args is ["--reset-admin-password", _];
var builder = WebApplication.CreateBuilder(resetAdminPassword ? [] : args);

builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseSqlite(builder.Configuration.GetConnectionString("DefaultConnection") ?? "Data Source=shop.db"));
builder.Services.AddScoped<OrderCancellationService>();
builder.Services.AddMemoryCache();
builder.Services.AddSingleton<LoginCodes>();
builder.Services.AddSingleton<StoreEmail>();
builder.Services.AddSingleton(Channel.CreateBounded<LoginCodeDelivery.Message>(
    new BoundedChannelOptions(100) { SingleReader = true, FullMode = BoundedChannelFullMode.Wait }));
builder.Services.AddSingleton<LoginCodeDelivery>();
builder.Services.AddHostedService(provider => provider.GetRequiredService<LoginCodeDelivery>());
builder.Services.AddScoped<StockNotificationService>();
builder.Services.AddHttpClient<IImageProcessingClient, ImageProcessingClient>((services, client) =>
{
    var baseUrl = services.GetRequiredService<IConfiguration>()["ImageProcessing:BaseUrl"];
    if (Uri.TryCreate(baseUrl, UriKind.Absolute, out var imageServiceUri) &&
        (imageServiceUri.Scheme == Uri.UriSchemeHttp || imageServiceUri.Scheme == Uri.UriSchemeHttps))
    {
        client.BaseAddress = imageServiceUri;
    }

    client.Timeout = TimeSpan.FromSeconds(45);
});
builder.Services.AddHttpClient<IAnalyticsProcessingClient, AnalyticsProcessingClient>((services, client) =>
{
    var baseUrl = services.GetRequiredService<IConfiguration>()["AnalyticsProcessing:BaseUrl"];
    if (Uri.TryCreate(baseUrl, UriKind.Absolute, out var analyticsServiceUri) &&
        (analyticsServiceUri.Scheme == Uri.UriSchemeHttp || analyticsServiceUri.Scheme == Uri.UriSchemeHttps))
    {
        client.BaseAddress = analyticsServiceUri;
    }

    client.Timeout = TimeSpan.FromSeconds(10);
});

builder.Services.AddIdentity<ApplicationUser, IdentityRole>(options =>
{
    // Упрощённые правила пароля для учебного проекта
    options.Password.RequiredLength = 6;
    options.Password.RequireNonAlphanumeric = false;
    options.Password.RequireUppercase = false;
    options.Password.RequireLowercase = false;
    options.Password.RequireDigit = false;
})
.AddEntityFrameworkStores<ApplicationDbContext>()
.AddDefaultTokenProviders();

builder.Services.ConfigureApplicationCookie(options =>
{
    options.LoginPath = "/Account/Login";
});

// Add services to the container.
builder.Services.AddAntiforgery(options => options.HeaderName = "RequestVerificationToken");
builder.Services.AddControllersWithViews(options =>
{
    options.Filters.Add(new Microsoft.AspNetCore.Mvc.AutoValidateAntiforgeryTokenAttribute());
});

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("email-login", context =>
        RateLimitPartition.GetFixedWindowLimiter(context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions { PermitLimit = 12, Window = TimeSpan.FromMinutes(5) }));
    options.AddPolicy("password-recovery", context =>
        RateLimitPartition.GetFixedWindowLimiter(context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions { PermitLimit = 8, Window = TimeSpan.FromMinutes(10) }));
});

var app = builder.Build();

if (resetAdminPassword)
{
    using var scope = app.Services.CreateScope();
    var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
    var admin = await users.FindByEmailAsync(args[1]);
    if (admin == null || !await users.IsInRoleAsync(admin, "Admin"))
    {
        Console.Error.WriteLine("Администратор не найден.");
        Environment.ExitCode = 1;
        return;
    }

    var password = Console.ReadLine() ?? "";
    var token = await users.GeneratePasswordResetTokenAsync(admin);
    var result = await users.ResetPasswordAsync(admin, token, password);
    Console.WriteLine(result.Succeeded ? "Пароль администратора обновлён." : string.Join(" ", result.Errors.Select(error => error.Description)));
    Environment.ExitCode = result.Succeeded ? 0 : 1;
    return;
}

// Создаём роль Admin и назначаем её пользователю из настроек.
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
    if (app.Configuration.GetValue<bool>("Database:ApplyMigrationsOnStartup"))
        await db.Database.MigrateAsync();

    var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
    var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

    if (!await roleManager.RoleExistsAsync("Admin"))
        await roleManager.CreateAsync(new IdentityRole("Admin"));

    var adminEmail = app.Configuration["AdminEmail"];
    if (!string.IsNullOrEmpty(adminEmail))
    {
        var admin = await userManager.FindByEmailAsync(adminEmail);
        if (admin != null && !await userManager.IsInRoleAsync(admin, "Admin"))
            await userManager.AddToRoleAsync(admin, "Admin");
    }

    if (app.Configuration.GetValue<bool>("Database:SeedDemoCatalog"))
        await SeedDemoCatalogAsync(db);
}

static async Task SeedDemoCatalogAsync(ApplicationDbContext db)
{
    await using var transaction = await db.Database.BeginTransactionAsync();
    var products = await db.Products.AsNoTracking()
        .OrderBy(product => product.Id)
        .Select(product => new { product.Id, product.Name })
        .ToListAsync();
    var migrationProducts = new[] { (1, "Джинсы"), (2, "Куртка"), (3, "Футболка"), (4, "Свитер") };
    if (products.Select(product => (product.Id, product.Name)).SequenceEqual(migrationProducts) &&
        !await db.ProductVariants.AnyAsync() &&
        !await db.ProductSizeGuides.AnyAsync() &&
        !await db.Orders.AnyAsync())
    {
        var catalogSeeds = new List<Product>
        {
            // Верхняя одежда
            new() { Name = "Куртка демисезонная", Price = 12900, Rating = 4.6, Description = "Состав: 100% полиэстер с водоотталкивающей пропиткой, лёгкий утеплитель." },
            new() { Name = "Пальто шерстяное прямое", Price = 16500, Rating = 4.8, Description = "Состав: 70% шерсть, 30% полиамид. Подкладка из гладкой вискозы." },
            new() { Name = "Ветровка лёгкая базовая", Price = 7400, Rating = 4.5, Description = "Состав: 100% нейлон. Свободный силуэт для прохладной погоды." },

            // Джинсы
            new() { Name = "Джинсы прямого кроя", Price = 4900, Rating = 4.7, Description = "Состав: 99% хлопок, 1% эластан. Плотный деним 13 унций." },
            new() { Name = "Джинсы свободные Wide", Price = 5400, Rating = 4.6, Description = "Состав: 100% хлопок. Классическая посадка и прямой низ." },
            new() { Name = "Джинсы зауженные Slim", Price = 4600, Rating = 4.4, Description = "Состав: 98% хлопок, 2% эластан. Комфортная посадка на каждый день." },

            // Брюки
            new() { Name = "Брюки чинос классические", Price = 4200, Rating = 4.7, Description = "Состав: 97% хлопок, 3% эластан. Мягкий хлопковый твил." },
            new() { Name = "Брюки прямые со стрелками", Price = 5100, Rating = 4.8, Description = "Состав: 65% полиэстер, 32% вискоза, 3% эластан." },
            new() { Name = "Брюки карго хлопковые", Price = 4800, Rating = 4.5, Description = "Состав: 100% хлопок рипстоп. Практичные боковые карманы." },

            // Худи и свитшоты
            new() { Name = "Худи оверсайз базовое", Price = 4500, Rating = 4.9, Description = "Состав: 80% хлопок, 20% полиэстер. Плотный футер 3-нитка." },
            new() { Name = "Свитшот с круглым вырезом", Price = 3900, Rating = 4.7, Description = "Состав: 100% хлопок. Мягкая петельчатая изнанка." },
            new() { Name = "Толстовка на молнии", Price = 4900, Rating = 4.6, Description = "Состав: 85% хлопок, 15% полиэстер. Удобный крой на каждый день." },

            // Футболки и лонгсливы
            new() { Name = "Футболка базовая плотная", Price = 1800, Rating = 4.9, Description = "Состав: 100% органический хлопок, плотность 240 г/м²." },
            new() { Name = "Лонгслив хлопковый", Price = 2400, Rating = 4.7, Description = "Состав: 95% хлопок, 5% эластан. Мягкий трикотаж." },
            new() { Name = "Футболка свободного кроя", Price = 2100, Rating = 4.8, Description = "Состав: 100% хлопок. Спущенная линия плеча." },

            // Свитеры и джемперы
            new() { Name = "Свитер крупной вязки", Price = 5200, Rating = 4.8, Description = "Состав: 50% шерсть мериноса, 50% акрил. Объёмная вязка." },
            new() { Name = "Джемпер базовый тонкий", Price = 4100, Rating = 4.6, Description = "Состав: 80% хлопок, 20% шерсть. Универсальный слой." },
            new() { Name = "Кардиган на пуговицах", Price = 5600, Rating = 4.7, Description = "Состав: 60% хлопок, 40% вискоза. Свободная посадка." },

            // Рубашки
            new() { Name = "Рубашка оксфорд классическая", Price = 3800, Rating = 4.8, Description = "Состав: 100% хлопок оксфорд. Аккуратный крой и воротник." },
            new() { Name = "Рубашка льняная свободная", Price = 4400, Rating = 4.7, Description = "Состав: 55% лён, 45% хлопок. Дышащая ткань для тёплой погоды." },
            new() { Name = "Рубашка фланелевая в клетку", Price = 4100, Rating = 4.6, Description = "Состав: 100% хлопок с мягким начёсом." },

            // Нижнее бельё
            new() { Name = "Комплект нижнего белья базовый", Price = 1600, Rating = 4.8, Description = "Состав: 95% хлопок, 5% эластан. Мягкий эластичный пояс." },
            new() { Name = "Трусы-боксёры хлопковые (2 шт.)", Price = 1400, Rating = 4.9, Description = "Состав: 95% хлопок, 5% эластан. Комфортная посадка." },

            // Носки
            new() { Name = "Носки высокие в рубчик (3 пары)", Price = 990, Rating = 4.9, Description = "Состав: 80% хлопок, 17% полиамид, 3% эластан." },
            new() { Name = "Носки укороченные базовые (3 пары)", Price = 890, Rating = 4.8, Description = "Состав: 82% хлопок, 15% полиамид, 3% эластан." }
        };

        db.Products.AddRange(catalogSeeds);
        await db.SaveChangesAsync();

        var sizes = new[] { "XS", "S", "M", "L", "XL" };
        var colors = new[] { "Белый", "Черный", "Синий", "Серый" };

        foreach (var product in catalogSeeds)
        {
            foreach (var size in sizes)
            {
                foreach (var color in colors)
                {
                    db.ProductVariants.Add(new ProductVariant
                    {
                        ProductId = product.Id,
                        Sku = $"LM-{product.Id}-{size}-{color[..2].ToUpperInvariant()}",
                        Size = size,
                        Color = color,
                        Stock = 10
                    });
                }
            }
        }

        await db.SaveChangesAsync();
    }

    await transaction.CommitAsync();
}

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();

app.UseRouting();
app.UseRateLimiter();

app.UseAuthentication();
app.UseAuthorization();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

app.MapGet("/health/ready", async (ApplicationDbContext db, CancellationToken cancellationToken) =>
    await db.Database.CanConnectAsync(cancellationToken)
        ? Results.Ok(new { status = "ok" })
        : Results.StatusCode(StatusCodes.Status503ServiceUnavailable));

app.Run();

public partial class Program;
