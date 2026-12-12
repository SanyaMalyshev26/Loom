using Loom.Data;
using Loom.Models;
using Loom.Services.Analytics;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Loom.Tests;

public class MonthlyBacktestTests
{
    private static readonly DateOnly Today = new(2026, 12, 12);

    private static Dictionary<DateOnly, decimal> Series(DateOnly end, int length) =>
        Enumerable.Range(1, length).ToDictionary(i => end.AddDays(-i), i => 100m + (i * 13 % 47));

    [Fact]
    public void Replays_the_live_forecast_for_each_completed_month()
    {
        var sales = Series(Today, 365);
        var forecast = SalesForecast.Calculate(Today, sales);
        var checks = forecast.Backtest.Months;
        Assert.Equal(6, checks.Count);
        for (int i = 0; i < checks.Count; i++)
        {
            var row = checks[i];
            Assert.Equal(new DateOnly(2026, 6 + i, 1), row.Month);
            Assert.Equal(new DateOnly(2026, 5 + i, 12), row.AsOf);
            var prior = sales.Where(p => p.Key < row.AsOf).ToDictionary();
            var replay = SalesForecast.Calculate(row.AsOf, prior);
            Assert.Equal(replay.Total, row.Ridge);
            Assert.Equal(replay.Days.Sum(d => sales[d.Date]), row.Actual);
        }
        var recent = sales.Where(p => p.Key >= new DateOnly(2026, 9, 1)).ToDictionary();
        Assert.Equal(forecast.Days, SalesForecast.Calculate(Today, recent).Days);
    }

    [Fact]
    public void Changing_the_gap_target_and_later_sales_cannot_change_predictions()
    {
        var sales = Series(Today, 365);
        var before = SalesForecast.Calculate(Today, sales).Backtest.Months[0];
        foreach (var date in sales.Keys.Where(d => d >= before.AsOf).ToList())
            sales[date] = 1000000m;
        var after = SalesForecast.Calculate(Today, sales).Backtest.Months[0];
        Assert.Equal(30000000m, after.Actual);
        Assert.NotEqual(before.Actual, after.Actual);
        Assert.Equal(before.Ridge, after.Ridge);
        Assert.Equal(before.Weekly, after.Weekly);
        Assert.Equal(before.FourWeeks, after.FourWeeks);
    }

    [Fact]
    public void Last_day_is_clamped_and_repeat_week_keeps_weekdays_across_the_gap()
    {
        var today = new DateOnly(2028, 3, 31);
        var sales = Series(today, 365);
        foreach (var date in sales.Keys.ToList())
            sales[date] = date.DayOfWeek == DayOfWeek.Tuesday ? 800m : 100m;
        var f = SalesForecast.Calculate(today, sales);
        var february = f.Backtest.Months[^1];
        Assert.Equal(new DateOnly(2028, 1, 31), february.AsOf);
        Assert.Equal(new DateOnly(2028, 2, 1), february.Month);
        Assert.Equal(29 * 100m + 5 * 700m, february.Weekly);
        Assert.Equal(february.Actual, february.Weekly);
        Assert.Equal(0m, f.Backtest.Weekly!.Mae);
        Assert.True(f.Backtest.Ridge!.Mae > 0);
        Assert.Equal(new DateOnly(2027, 11, 30), f.Backtest.Months[3].AsOf);
    }

    [Fact]
    public void Weekday_average_uses_only_four_previous_weeks_and_includes_missing_days()
    {
        var asOf = new DateOnly(2026, 10, 12); // Понедельник
        var sales = Series(asOf, 60);
        for (int i = 1; i <= 28; i++) sales[asOf.AddDays(-i)] = 100m;
        sales.Remove(asOf.AddDays(-1));
        sales[asOf.AddDays(-8)] = 200m;
        sales[asOf.AddDays(-15)] = 300m;
        sales[asOf.AddDays(-22)] = 500m;
        sales[asOf.AddDays(-29)] = 99999m;
        sales[asOf] = 99999m;
        var november = SalesForecast.Calculate(Today, sales).Backtest.Months.Last();
        Assert.Equal(asOf, november.AsOf);
        // Пять воскресений по (0 + 200 + 300 + 500) / 4, остальные дни по 100.
        Assert.Equal(3750m, november.FourWeeks);
        Assert.Equal(2500m, november.Weekly);
    }

    [Fact]
    public void Monthly_metrics_use_absolute_total_errors_and_include_zero_months()
    {
        var result = new MonthlyBacktest([
            new(new(2026, 8, 12), new(2026, 9, 1), 0m, 20m, 40m, 10m),
            new(new(2026, 9, 12), new(2026, 10, 1), 200m, 180m, 210m, 180m)
        ]);
        Assert.Equal(new ForecastErrors(20m, 20m), result.Ridge);
        Assert.Equal(new ForecastErrors(25m, 25m), result.Weekly);
        Assert.Equal(new ForecastErrors(15m, 15m), result.FourWeeks);
    }

    [Fact]
    public void History_must_be_sufficient_at_issue_time_and_zero_actual_has_no_percentage()
    {
        var asOf = new DateOnly(2026, 10, 12);
        var sales = Series(asOf, 27);
        var empty = SalesForecast.Calculate(Today, sales).Backtest;
        Assert.Empty(empty.Months);
        Assert.Null(empty.Ridge);
        Assert.Null(empty.Weekly);
        sales[asOf.AddDays(-28)] = 100m;
        var result = SalesForecast.Calculate(Today, sales).Backtest;
        var row = Assert.Single(result.Months);
        Assert.Equal(0m, row.Actual);
        Assert.Equal(row.Ridge, result.Ridge!.Mae);
        Assert.Null(result.Ridge.Wape);
        Assert.Null(result.Weekly!.Wape);
        Assert.Null(result.FourWeeks!.Wape);
    }

    [Fact]
    public async Task Reconstructs_orders_before_cancellation_and_skips_unknown_cancellation_times()
    {
        await using var db = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlite("Data Source=:memory:").Options);
        await db.Database.OpenConnectionAsync();
        await db.Database.MigrateAsync();
        db.Users.Add(new ApplicationUser { Id = "past", UserName = "past" });
        var asOf = new DateOnly(2026, 10, 12);
        var cutoff = asOf.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        foreach (var i in Enumerable.Range(1, 40))
            db.Orders.Add(new Order { UserId = "past", CreatedAt = cutoff.AddDays(-i), Total = 100m });
        var order = new Order { UserId = "past", CreatedAt = cutoff.AddDays(-1), Total = 700m,
            Status = OrderStatuses.Cancelled };
        db.Orders.Add(order);
        await db.SaveChangesAsync();

        async Task<MonthlyBacktest> Check() =>
            (await SalesForecast.LoadAsync(db, Today, false, CancellationToken.None)).Backtest;
        Assert.Empty((await Check()).Months);
        var cancellation = new OrderHistoryEntry { OrderId = order.Id, Status = OrderStatuses.Cancelled,
            EventType = OrderHistoryEventTypes.CustomerCancelled, CreatedAt = cutoff };
        db.OrderHistory.Add(cancellation);
        await db.SaveChangesAsync();
        var later = Assert.Single((await Check()).Months);
        Assert.Equal(3000m + 5 * 700m, later.Weekly); // В ноябре 2026 года пять воскресений.
        cancellation.CreatedAt = cutoff.AddTicks(-1);
        await db.SaveChangesAsync();
        var earlier = Assert.Single((await Check()).Months);
        Assert.Equal(3000m, earlier.Ridge);
        Assert.Equal(3000m, earlier.Weekly);
        Assert.NotEqual(later.Ridge, earlier.Ridge);
    }
}
