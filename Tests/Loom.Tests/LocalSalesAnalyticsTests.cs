using Loom.Services.Analytics;
using Xunit;

namespace Loom.Tests;

public class LocalSalesAnalyticsTests
{
    private static Task<SalesInsights> Analyze(string end, params DailySales[] daily) =>
        new LocalSalesAnalytics().AnalyzeSalesAsync(new SalesReport("2026-10-01", end, "RUB",
            new SalesSummary(daily.Sum(d => d.Orders), daily.Sum(d => d.Revenue), 0, 0), daily,
            [new TopProductSales(1, "Jeans", 4, 500)]), CancellationToken.None);

    [Fact]
    public async Task Includes_empty_days_and_matches_previous_report()
    {
        var result = await Analyze("2026-10-04", new DailySales("2026-10-01", 1, 100, 1),
            new DailySales("2026-10-02", 1, 100, 1), new DailySales("2026-10-04", 1, 400, 3));
        Assert.Equal("200.00", result.AverageOrderValue);
        Assert.Equal("150.00", result.AverageDailyRevenue);
        Assert.Equal("2026-10-04", result.BestSalesDay?.Date);
        Assert.Equal("100.0", result.RevenueChangePercent);
        Assert.Equal("up", result.RevenueTrend);
        Assert.Equal("83.3", result.TopProductsRevenueSharePercent);
    }

    [Fact]
    public async Task Handles_zero_sales_and_new_sales()
    {
        var empty = await Analyze("2026-10-02");
        Assert.Null(empty.AverageOrderValue);
        Assert.Null(empty.BestSalesDay);
        Assert.Null(empty.TopProductsRevenueSharePercent);
        Assert.Equal("unchanged", empty.RevenueTrend);
        var sales = await Analyze("2026-10-03", new DailySales("2026-10-02", 1, 500, 1));
        Assert.Equal("new_sales", sales.RevenueTrend);
        Assert.Null(sales.RevenueChangePercent);
    }

    [Fact]
    public async Task Odd_period_compares_daily_averages_and_breaks_ties_by_date()
    {
        var result = await Analyze("2026-10-03", new DailySales("2026-10-02", 1, 500, 1),
            new DailySales("2026-10-01", 1, 500, 1));
        Assert.Equal("2026-10-01", result.BestSalesDay?.Date);
        Assert.Equal("-50.0", result.RevenueChangePercent);
        Assert.Equal("down", result.RevenueTrend);
    }
}
