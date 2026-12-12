using Loom.Data;
using Loom.Models;
using Loom.Services;
using Loom.Services.Analytics;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Loom.Tests;

public class DemoHistoryTests
{
    [Fact]
    public async Task Refuses_normal_database()
    {
        await using var db = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlite("Data Source=:memory:").Options);
        await Assert.ThrowsAsync<InvalidOperationException>(() => DemoSalesHistory.SeedAsync(db, DateTime.UtcNow));
    }

    [Fact]
    public async Task Year_of_orders_is_consistent_and_seeded_once()
    {
        var dir = Directory.CreateTempSubdirectory("loom-history-");
        try
        {
            var path = Path.Combine(dir.FullName, DemoSalesHistory.Database);
            await using var db = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseSqlite($"Data Source={path};Pooling=False").Options);
            await db.Database.MigrateAsync();
            db.ProductVariants.Add(new ProductVariant { ProductId = 1, Size = "M", Color = "Синий", Stock = 10, Sku = "TEST" });
            await db.SaveChangesAsync();
            var today = new DateTime(2028, 3, 1, 0, 0, 0, DateTimeKind.Utc);
            await DemoSalesHistory.SeedAsync(db, today);
            db.ChangeTracker.Clear();
            var orders = await db.Orders.AsNoTracking().Include(o => o.Items).Include(o => o.History)
                .AsSplitQuery().ToListAsync();
            Assert.True(orders.Count > 2500);
            Assert.Equal(today.AddMonths(-12), orders.Min(o => o.CreatedAt).Date);
            Assert.Equal(today.AddDays(-1), orders.Max(o => o.CreatedAt).Date);
            Assert.True(orders.Select(o => o.CreatedAt.Date).Distinct().Count() < 366);
            Assert.Contains(orders, o => o.Status == OrderStatuses.Cancelled);
            Assert.Contains(orders, o => o.PaymentStatus == PaymentStatuses.Paid);
            foreach (var o in orders)
            {
                Assert.Equal(o.Total, o.Items.Sum(i => i.Quantity * i.UnitPrice));
                var last = o.History.MaxBy(e => e.CreatedAt)!;
                Assert.Equal(o.Status, last.Status);
                Assert.Equal(o.PaymentStatus, last.PaymentStatus);
                Assert.True(last.CreatedAt < today);
            }
            int units = orders.Where(o => o.Status != OrderStatuses.Cancelled).SelectMany(o => o.Items).Sum(i => i.Quantity);
            int stock = (await db.ProductVariants.SingleAsync()).Stock;
            Assert.InRange(stock, 2, 11);
            Assert.Equal(0, (stock + units) % 10);
            await DemoSalesHistory.SeedAsync(db, today.AddDays(1));
            Assert.Equal(orders.Count, await db.Orders.CountAsync());
            Assert.Equal(stock, (await db.ProductVariants.AsNoTracking().SingleAsync()).Stock);
            var forecast = await SalesForecast.LoadAsync(db, DateOnly.FromDateTime(today), false, CancellationToken.None);
            Assert.Equal(30, forecast.Days.Count);
            Assert.True(forecast.Total > 0);
            Assert.Equal(MonthlyBacktest.Limit, forecast.Backtest.Months.Count);
            foreach (var row in forecast.Backtest.Months)
            {
                var actual = orders.Where(o => o.Status != OrderStatuses.Cancelled &&
                    o.CreatedAt.Year == row.Month.Year && o.CreatedAt.Month == row.Month.Month).Sum(o => o.Total);
                Assert.Equal(actual, row.Actual);
            }
        }
        finally { dir.Delete(true); }
    }
}
