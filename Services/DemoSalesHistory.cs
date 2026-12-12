using Loom.Data;
using Loom.Models;
using Microsoft.EntityFrameworkCore;

namespace Loom.Services;

public static class DemoSalesHistory
{
    private const string Prefix = "loom-sample-";
    public const string Database = "shop.db.demo";

    public static void Archive()
    {
        if (!File.Exists(Database)) return;
        if (new[] { "-wal", "-shm", "-journal" }.Any(s => File.Exists(Database + s)))
            throw new InvalidOperationException("Сначала закройте демомагазин и соединения с его базой.");
        string backup = $"{Database}.{DateTime.UtcNow:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.bak";
        File.Move(Database, backup);
        Console.WriteLine($"Предыдущая демобаза сохранена в {backup}");
    }

    public static async Task SeedAsync(ApplicationDbContext db, DateTime utcToday)
    {
        var connection = db.Database.GetDbConnection();
        if (Path.GetFileName(connection.DataSource) != Database)
            throw new InvalidOperationException("История предназначена только для демобазы.");

        await using var tx = await db.Database.BeginTransactionAsync();
        if (await db.Orders.AnyAsync(o => o.UserId.StartsWith(Prefix))) return;

        var variants = await db.ProductVariants.Include(v => v.Product)
            .Where(v => v.IsActive && v.Product!.Price > 0)
            .OrderBy(v => v.Id).ToArrayAsync();
        if (variants.Length == 0) throw new InvalidOperationException("В демобазе нет активных вариантов.");
        var random = new Random(34113);
        var customers = Enumerable.Range(1, 120).Select(i => new ApplicationUser
        {
            Id = $"{Prefix}{i:D3}", UserName = $"sample-{i:D3}", NormalizedUserName = $"SAMPLE-{i:D3}",
            FirstName = "Покупатель", LastName = $"№{i:D3}", LockoutEnabled = true,
            LockoutEnd = DateTimeOffset.MaxValue
        }).ToArray();
        db.Users.AddRange(customers);
        await db.SaveChangesAsync();

        var end = utcToday.Date;
        var start = end.AddMonths(-12);
        var orders = new List<Order>();
        for (var day = start; day < end; day = day.AddDays(1))
        {
            int age = (end - day).Days;
            int index = (day - start).Days;
            if (index % 53 == 17 && age > 7) continue;
            double season = day.Month switch { 11 or 12 => 1.35, 1 or 7 => 0.75, _ => 1 };
            double weekend = day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday ? 1.5 : 1;
            double promo = day.Day is 10 or 25 ? 1.6 : 1;
            int count = (int)Math.Round((8 + index / 100.0) * season * weekend * promo) + random.Next(-2, 3);
            for (int i = 0; i < count; i++)
            {
                var order = new Order
                {
                    UserId = customers[random.Next(customers.Length)].Id,
                    CreatedAt = day.AddMinutes(random.Next(420, 1320)),
                    ShippingAddressTitle = "Учебный адрес", ShippingCity = "Саранск",
                    ShippingStreet = $"Демо, дом {random.Next(1, 100)}"
                };
                SetHistory(order, age, i, random);
                int lines = Math.Min(variants.Length, random.Next(100) < 35 ? 2 : 1);
                int first = random.Next(variants.Length);
                for (int j = 0; j < lines; j++)
                {
                    int id = j == 0 ? first : (first + random.Next(1, variants.Length)) % variants.Length;
                    var v = variants[id];
                    int qty = random.Next(100) < 12 ? 2 : 1;
                    if (order.Status != OrderStatuses.Cancelled)
                    {
                        // Model replenishment in lots of 10, leaving stock for live checkout.
                        if (v.Stock < qty + 2) v.Stock += 10;
                        v.Stock -= qty;
                    }
                    order.Items.Add(new OrderItem
                    {
                        ProductId = v.ProductId, ProductName = v.Product!.Name, ProductVariantId = v.Id,
                        VariantSku = v.Sku, VariantSize = v.Size, VariantColor = v.Color,
                        Quantity = qty, UnitPrice = v.Product.Price
                    });
                }
                order.Total = order.Items.Sum(item => item.UnitPrice * item.Quantity);
                orders.Add(order);
            }
        }
        db.Orders.AddRange(orders.OrderBy(o => o.CreatedAt));
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        Console.WriteLine($"Демобаза — {orders.Count} заказов с {start:dd.MM.yyyy} по {end.AddDays(-1):dd.MM.yyyy} UTC.");
    }

    private static void SetHistory(Order order, int age, int number, Random random)
    {
        void Record(string action, string status, int minutes)
        {
            order.Status = status;
            order.History.Add(new OrderHistoryEntry
            {
                CreatedAt = order.CreatedAt.AddMinutes(minutes), EventType = action,
                Status = status, PaymentStatus = order.PaymentStatus
            });
        }
        Record(OrderHistoryEventTypes.Created, OrderStatuses.New, 0);
        if (age == 1 && number == 0) return;
        if (random.Next(100) < 7 && (age > 3 || number > 3))
        {
            Record(OrderHistoryEventTypes.CustomerCancelled, OrderStatuses.Cancelled, 20);
            return;
        }
        Record(OrderHistoryEventTypes.StatusChanged, OrderStatuses.Confirmed, 45);
        if (age == 1) return;
        Record(OrderHistoryEventTypes.StatusChanged, OrderStatuses.Shipped, 1440);
        if (age == 2) return;
        Record(OrderHistoryEventTypes.StatusChanged, OrderStatuses.Delivered, 2880);
        if (age == 3 && number == 0) return;
        order.PaymentStatus = PaymentStatuses.Paid;
        Record(OrderHistoryEventTypes.PaymentReceived, OrderStatuses.Delivered, 2885);
    }
}
