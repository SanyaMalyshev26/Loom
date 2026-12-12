using Loom.Data;
using Loom.Models;
using Microsoft.EntityFrameworkCore;

namespace Loom.Services.Analytics;

public sealed record ForecastDay(DateOnly Date, decimal Revenue);

public sealed record SalesForecast(
    DateOnly Today, DateOnly Target, bool Demo, int HistoryDays, int ActiveDays,
    IReadOnlyList<ForecastDay> Days, decimal? ValidationMae, decimal? WeeklyMae,
    MonthlyBacktest Backtest)
{
    public decimal Total => Days.Sum(d => d.Revenue);
    public DateOnly Start => Today.AddDays(-HistoryDays);
    private const int TrainingMonths = 3;
    private const int BaselineWeeks = 4;
    public const int MinimumDays = 7 * BaselineWeeks;
    public const int MinimumActive = 7;

    private static DateOnly MonthStart(DateOnly date) => new(date.Year, date.Month, 1);

    // Обучение заканчивается перед датой расчёта в месяце, предшествующем цели.
    private static DateOnly TrainingStart(DateOnly target) => target.AddMonths(-1 - TrainingMonths);
    private static DateOnly Earliest(DateOnly today) =>
        TrainingStart(MonthStart(today).AddMonths(-MonthlyBacktest.Limit));

    private sealed record Cancellation(DateOnly Sale, decimal Total, DateTime? CancelledAt);

    public static async Task<SalesForecast> LoadAsync(
        ApplicationDbContext db, DateOnly today, bool demo, CancellationToken token)
    {
        var from = Earliest(today);
        if (demo)
        {
            // Отдельный пример в памяти. Начало обучающего окна задаёт уровень продаж.
            var anchor = MonthStart(today).AddMonths(-TrainingMonths);
            var example = new Dictionary<DateOnly, decimal>();
            for (var date = from; date < today; date = date.AddDays(1))
            {
                int i = date.DayNumber - anchor.DayNumber;
                int weekend = date.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday ? 4200 : 0;
                example[date] = 8500m + i * 35 + Math.Abs(i * 137 % 1100) + weekend;
            }
            return Calculate(today, example, true);
        }

        var start = from.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var end = today.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var orders = await db.Orders.AsNoTracking()
            .Where(o => o.CreatedAt >= start && o.CreatedAt < end)
            .Select(o => new
            {
                o.CreatedAt, o.Total, o.Status,
                CancelledAt = o.Status == OrderStatuses.Cancelled
                    ? o.History.Where(h => h.EventType == OrderHistoryEventTypes.AdminCancelled ||
                                          h.EventType == OrderHistoryEventTypes.CustomerCancelled)
                        .Min(h => (DateTime?)h.CreatedAt)
                    : null
            }).ToListAsync(token);
        var daily = orders.Where(o => o.Status != OrderStatuses.Cancelled)
            .GroupBy(o => DateOnly.FromDateTime(o.CreatedAt))
            .ToDictionary(g => g.Key, g => g.Sum(o => o.Total));
        var cancellations = orders.Where(o => o.Status == OrderStatuses.Cancelled)
            .Select(o => new Cancellation(DateOnly.FromDateTime(o.CreatedAt), o.Total, o.CancelledAt)).ToList();
        return Calculate(today, daily, false, cancellations);
    }

    public static SalesForecast Calculate(DateOnly today, IReadOnlyDictionary<DateOnly, decimal> daily,
        bool demo = false) => Calculate(today, daily, demo, []);

    private static SalesForecast Calculate(DateOnly today, IReadOnlyDictionary<DateOnly, decimal> daily,
        bool demo, List<Cancellation> cancellations)
    {
        var target = MonthStart(today).AddMonths(1);
        var current = TrainingWindow.Create(daily, TrainingStart(target), today);
        var checks = new List<MonthCheck>();
        for (int i = MonthlyBacktest.Limit; i >= 1; i--)
        {
            var month = MonthStart(today).AddMonths(-i);
            // AddMonths ограничивает число последним днём короткого месяца.
            var asOf = today.AddMonths(-i - 1);
            var train = PastWindow(TrainingStart(month), asOf);
            if (train is not { Ready: true }) continue;
            var predicted = train.Forecast(month);
            decimal actual = predicted.Sum(d => daily.GetValueOrDefault(d.Date));
            decimal weekly = predicted.Sum(d => train.RepeatWeek(d.Date));
            decimal fourWeeks = predicted.Sum(d => train.WeekdayMean(d.Date));
            checks.Add(new(asOf, month, actual, predicted.Sum(d => d.Revenue), weekly, fourWeeks));
        }

        decimal? mae = null, weeklyMae = null;
        var week = today.AddDays(-7);
        if (current.Ready && PastWindow(TrainingStart(target), week) is { Ready: true } previous)
        {
            var predictions = previous.Predict(7);
            decimal Error(Func<int, decimal> predict) => Math.Round(Enumerable.Range(0, 7)
                .Average(i => Math.Abs(predict(i) - daily.GetValueOrDefault(week.AddDays(i)))), 2);
            mae = Error(i => (decimal)predictions[i]);
            weeklyMae = Error(i => previous.RepeatWeek(week.AddDays(i)));
        }

        return new(today, target, demo, current.Values.Length, current.Active,
            current.Ready ? current.Forecast(target) : [], mae, weeklyMae, new(checks));

        TrainingWindow? PastWindow(DateOnly from, DateOnly asOf)
        {
            // На начало дня расчёта более поздние отмены ещё неизвестны.
            var snapshot = new Dictionary<DateOnly, decimal>(daily);
            var cutoff = asOf.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
            foreach (var order in cancellations)
            {
                if (order.Sale < from || order.Sale >= asOf) continue;
                if (order.CancelledAt is null) return null; // Старый заказ без точной даты отмены.
                if (order.CancelledAt >= cutoff)
                    snapshot[order.Sale] = snapshot.GetValueOrDefault(order.Sale) + order.Total;
            }
            return TrainingWindow.Create(snapshot, from, asOf);
        }
    }

    private sealed record TrainingWindow(DateOnly Start, DateOnly AsOf, double[] Values, int Active)
    {
        public bool Ready => Values.Length >= MinimumDays && Active >= MinimumActive;

        public static TrainingWindow Create(IReadOnlyDictionary<DateOnly, decimal> daily,
            DateOnly from, DateOnly asOf)
        {
            // До первого заказа неизвестно, работал ли магазин.
            var start = daily.Keys.Where(d => d >= from && d < asOf).DefaultIfEmpty(asOf).Min();
            var values = Enumerable.Range(0, asOf.DayNumber - start.DayNumber)
                .Select(i => (double)daily.GetValueOrDefault(start.AddDays(i))).ToArray();
            return new(start, asOf, values, values.Count(v => v > 0));
        }

        // Смещение учитывает дни между расчётом и началом целевого месяца.
        private decimal SameWeekday(DateOnly date, int weeksBack) =>
            (decimal)Values[Values.Length - 7 * weeksBack + (date.DayNumber - AsOf.DayNumber) % 7];

        public decimal RepeatWeek(DateOnly date) => SameWeekday(date, 1);

        public decimal WeekdayMean(DateOnly date) => Math.Round(Enumerable.Range(1, BaselineWeeks)
            .Average(week => SameWeekday(date, week)), 2);

        public double[] Predict(int days) => new RidgeAutoregression(Start, Values).Predict(Start, Values, days);

        public ForecastDay[] Forecast(DateOnly month)
        {
            int skip = month.DayNumber - AsOf.DayNumber;
            int count = DateTime.DaysInMonth(month.Year, month.Month);
            var raw = Predict(skip + count);
            return Enumerable.Range(0, count).Select(i =>
                new ForecastDay(month.AddDays(i), Math.Round((decimal)raw[skip + i], 2))).ToArray();
        }
    }
}
