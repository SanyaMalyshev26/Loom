using System.Net;
using Loom.Data;
using Loom.Models;
using Loom.Services.Analytics;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Loom.Tests;

public class SalesForecastTests
{
    private static readonly DateOnly Today = new(2026, 12, 9);
    private static Dictionary<DateOnly, decimal> Constant(DateOnly today, int count) =>
        Enumerable.Range(1, count).ToDictionary(i => today.AddDays(-i), _ => 100m);

    [Fact]
    public void Forecast_calendar_and_constant_series()
    {
        var sales = Constant(Today, 120);
        sales[Today] = 100000;
        sales[Today.AddDays(1)] = 99999;
        var f = SalesForecast.Calculate(Today, sales);
        Assert.Equal(new DateOnly(2026, 9, 1), f.Start);
        Assert.Equal(new DateOnly(2027, 1, 1), f.Target);
        Assert.Equal(31, f.Days.Count);
        Assert.Equal(new DateOnly(2027, 1, 31), f.Days[^1].Date);
        Assert.Equal(3100m, f.Total);
        Assert.Equal(0m, f.ValidationMae);
        Assert.Equal(0m, f.WeeklyMae);
        var january = new DateOnly(2028, 1, 31);
        var leap = SalesForecast.Calculate(january, Constant(january, 55));
        Assert.Equal(29, leap.Days.Count);
        Assert.Equal(2900m, leap.Total);
    }

    [Fact]
    public void Forecast_sparse_history_and_missing_days()
    {
        Assert.Empty(SalesForecast.Calculate(Today, Constant(Today, 0)).Days);
        Assert.Empty(SalesForecast.Calculate(Today, Constant(Today, 27)).Days);
        var sparse = Constant(Today, 5);
        sparse[Today.AddDays(-40)] = 100;
        Assert.Empty(SalesForecast.Calculate(Today, sparse).Days);
        sparse[Today.AddDays(-20)] = 100;
        var f = SalesForecast.Calculate(Today, sparse);
        Assert.Equal(40, f.HistoryDays);
        Assert.Equal(7, f.ActiveDays);
        Assert.Null(f.ValidationMae);
        Assert.All(f.Days, day => Assert.InRange(day.Revenue, 0m, 200m));
        Assert.Equal(f.Total, f.Days.Sum(day => day.Revenue));
    }

    [Fact]
    public void Forecast_learns_weekday_pattern()
    {
        var sales = Constant(Today, 60);
        foreach (var date in sales.Keys.ToArray())
            if (date.DayOfWeek == DayOfWeek.Sunday) sales[date] = 900;
        var days = SalesForecast.Calculate(Today, sales).Days;
        Assert.True(days.Where(d => d.Date.DayOfWeek == DayOfWeek.Sunday).Average(d => d.Revenue)
            > 2 * days.Where(d => d.Date.DayOfWeek == DayOfWeek.Tuesday).Average(d => d.Revenue));
    }

    [Fact]
    public void Forecast_validation_does_not_train_on_holdout()
    {
        var sales = Constant(Today, 50);
        for (int i = 1; i <= 7; i++) sales[Today.AddDays(-i)] = 700;
        var f = SalesForecast.Calculate(Today, sales);
        Assert.Equal(600m, f.ValidationMae);
        Assert.Equal(600m, f.WeeklyMae);
        Assert.True(f.Total > 3100);
    }

    [Fact]
    public async Task Forecast_page_demo_and_store_are_separate()
    {
        var file = Path.Combine(Path.GetTempPath(), $"loom-forecast-{Guid.NewGuid():N}.db");
        var connection = $"Data Source={file};Pooling=False";
        try
        {
            await using var db = new ApplicationDbContext(
                new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(connection).Options);
            await db.Database.MigrateAsync();
            await using var factory = new OrderWorkflowTests.TestApplicationFactory(connection);
            using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
                { HandleCookies = false, AllowAutoRedirect = false });
            const string page = "/Admin/Analytics/Sales/Page?from=2000-01-01&to=2000-01-01";
            var empty = WebUtility.HtmlDecode(await client.GetStringAsync(page));
            Assert.Contains("Пока не хватает заказов", empty);
            var service = (OrderWorkflowTests.TestAnalyticsProcessingClient)
                factory.Services.GetRequiredService<IAnalyticsProcessingClient>();
            service.IsUnavailable = true;
            var demo = WebUtility.HtmlDecode(await client.GetStringAsync(page + "&demo=true"));
            Assert.Contains("Прогноз построен на вымышленных продажах", demo);
            Assert.Contains("временно недоступны", demo);
            Assert.Contains("data-forecast-total", demo);
            Assert.Contains("data-checked-months=\"6\"", demo);
            Assert.Contains("Факт и прогноз по месяцам", demo);
            Assert.Contains("WAPE", demo);
            Assert.Contains("Среднее за 4 недели", demo);
            Assert.False(await db.Orders.AnyAsync());

            var today = DateTime.UtcNow.Date;
            db.Users.Add(new ApplicationUser { Id = "forecast", UserName = "forecast" });
            for (int i = 1; i <= 45; i++)
            {
                foreach (var value in new[] { 70m, 30m })
                    db.Orders.Add(new Order { UserId = "forecast", CreatedAt = today.AddDays(-i), Total = value });
            }
            db.Orders.Add(new Order { UserId = "forecast", CreatedAt = today.AddDays(-2),
                Status = OrderStatuses.Cancelled, Total = 50000 });
            await db.SaveChangesAsync();
            var real = WebUtility.HtmlDecode(await client.GetStringAsync(page));
            int total = DateTime.DaysInMonth(today.AddMonths(1).Year, today.AddMonths(1).Month) * 100;
            Assert.Contains($"data-forecast-total=\"{total}\"", real);
            Assert.Contains("Для проверки нужен завершённый месяц", real);
            Assert.DoesNotContain("data-checked-months", real);
            Assert.DoesNotContain("Прогноз построен на вымышленных продажах", real);
        }
        finally
        {
            foreach (var suffix in new[] { "", "-wal", "-shm" }) File.Delete(file + suffix);
        }
    }
}
