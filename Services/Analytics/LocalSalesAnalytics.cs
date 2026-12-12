using System.Globalization;

namespace Loom.Services.Analytics;

public sealed class LocalSalesAnalytics : IAnalyticsProcessingClient
{
    private static string Format(decimal number, int places = 2) =>
        Math.Round(number, places, MidpointRounding.AwayFromZero)
            .ToString($"F{places}", CultureInfo.InvariantCulture);

    public Task<SalesInsights> AnalyzeSalesAsync(SalesReport report, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var start = DateOnly.ParseExact(report.From, "yyyy-MM-dd", CultureInfo.InvariantCulture);
        var end = DateOnly.ParseExact(report.To, "yyyy-MM-dd", CultureInfo.InvariantCulture);
        int days = end.DayNumber - start.DayNumber + 1;
        var summary = report.Summary;
        var best = report.Daily.OrderByDescending(d => d.Revenue)
            .ThenByDescending(d => d.Orders).ThenBy(d => d.Date, StringComparer.Ordinal).FirstOrDefault();

        // Include zero-sales days in both denominators, even when Daily is sparse.
        string trend = "insufficient_data";
        string? change = null;
        int firstDays = days / 2;
        if (firstDays > 0)
        {
            string split = start.AddDays(firstDays).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            decimal first = report.Daily.Where(d => string.CompareOrdinal(d.Date, split) < 0)
                .Sum(d => d.Revenue) / firstDays;
            decimal second = report.Daily.Where(d => string.CompareOrdinal(d.Date, split) >= 0)
                .Sum(d => d.Revenue) / (days - firstDays);
            if (first == 0)
                trend = second > 0 ? "new_sales" : "unchanged";
            else
            {
                decimal percent = Math.Round((second - first) / first * 100, 1, MidpointRounding.AwayFromZero);
                change = Format(percent, 1);
                trend = percent > 0 ? "up" : percent < 0 ? "down" : "unchanged";
            }
        }

        return Task.FromResult(new SalesInsights(report.CurrencyCode,
            summary.Orders > 0 ? Format(summary.Revenue / summary.Orders) : null,
            Format(summary.Revenue / days),
            best is { Revenue: > 0 } ? new BestSalesDay(best.Date, Format(best.Revenue), best.Orders, best.UnitsSold) : null,
            change, trend, summary.Revenue > 0
                ? Format(report.TopProducts.Sum(p => p.Revenue) / summary.Revenue * 100, 1) : null));
    }
}
