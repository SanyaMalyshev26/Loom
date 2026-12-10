using Loom.Data;
using Loom.Models;
using Microsoft.EntityFrameworkCore;

namespace Loom.Services.Analytics;

public sealed record ForecastDay(DateOnly Date, decimal Revenue);

public sealed record SalesForecast(
    DateOnly Today, DateOnly Target, bool Demo, int HistoryDays, int ActiveDays,
    IReadOnlyList<ForecastDay> Days, decimal? ValidationMae, decimal? WeeklyMae)
{
    public decimal Total => Days.Sum(d => d.Revenue);
    public DateOnly Start => Today.AddDays(-HistoryDays);
    public const int MinimumDays = 28;
    public const int MinimumActive = 7;

    public static async Task<SalesForecast> LoadAsync(
        ApplicationDbContext db, DateOnly today, bool demo, CancellationToken token)
    {
        var from = today.AddDays(1 - today.Day).AddMonths(-2);
        if (demo)
        {
            // Generated locally. Never persisted or mixed with store orders.
            var example = Enumerable.Range(0, today.DayNumber - from.DayNumber)
                .ToDictionary(i => from.AddDays(i), i =>
                    8500m + i * 35 + (i * 137 % 1100) +
                    (from.AddDays(i).DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday ? 4200 : 0));
            return Calculate(today, example, true);
        }

        var start = from.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var end = today.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var orders = await db.Orders.AsNoTracking()
            .Where(o => o.CreatedAt >= start && o.CreatedAt < end && o.Status != OrderStatuses.Cancelled)
            .Select(o => new { o.CreatedAt, o.Total }).ToListAsync(token);
        var daily = orders.GroupBy(o => DateOnly.FromDateTime(o.CreatedAt))
            .ToDictionary(g => g.Key, g => g.Sum(o => o.Total));
        return Calculate(today, daily);
    }

    public static SalesForecast Calculate(DateOnly today, IReadOnlyDictionary<DateOnly, decimal> daily,
        bool demo = false)
    {
        var target = today.AddDays(1 - today.Day).AddMonths(1);
        var earliest = target.AddMonths(-3);
        // Do not infer a stretch of zero sales before the first observed order.
        var start = daily.Keys.Where(d => d >= earliest && d < today).DefaultIfEmpty(today).Min();
        int n = today.DayNumber - start.DayNumber;
        var history = Enumerable.Range(0, n)
            .Select(i => (double)daily.GetValueOrDefault(start.AddDays(i))).ToArray();
        int active = history.Count(v => v > 0);
        if (n < MinimumDays || active < MinimumActive)
            return new(today, target, demo, n, active, [], null, null);

        // Seven-day holdout. Forecast all seven steps without injecting actuals.
        decimal? mae = null, weeklyMae = null;
        var train = history[..^7];
        if (train.Length >= MinimumDays && train.Count(v => v > 0) >= MinimumActive)
        {
            var validation = new RidgeAutoregression(start, train).Predict(start, train, 7);
            decimal Error(double[] predictions) => Math.Round((decimal)Enumerable.Range(0, 7)
                .Average(i => Math.Abs(predictions[i] - history[n - 7 + i])), 2);
            mae = Error(validation);
            weeklyMae = Error(train[^7..]);
        }

        // Refit on all completed days. Bridge the current month, then keep only the target.
        int skip = target.DayNumber - today.DayNumber;
        int count = DateTime.DaysInMonth(target.Year, target.Month);
        var raw = new RidgeAutoregression(start, history).Predict(start, history, skip + count);
        var days = Enumerable.Range(0, count).Select(i =>
            new ForecastDay(target.AddDays(i), Math.Round((decimal)raw[skip + i], 2))).ToArray();
        return new(today, target, demo, n, active, days, mae, weeklyMae);
    }
}
