namespace Loom.Services.Analytics;

public sealed record SalesSummary(int Orders, decimal Revenue, decimal PaidRevenue, int UnitsSold);

public sealed record DailySales(string Date, int Orders, decimal Revenue, int UnitsSold);

public sealed record TopProductSales(int ProductId, string ProductName, int UnitsSold, decimal Revenue);

public sealed record SalesReport(
    string From,
    string To,
    string CurrencyCode,
    SalesSummary Summary,
    IReadOnlyList<DailySales> Daily,
    IReadOnlyList<TopProductSales> TopProducts);

public sealed record BestSalesDay(string Date, string Revenue, int Orders, int UnitsSold);

public sealed record SalesInsights(
    string CurrencyCode,
    string? AverageOrderValue,
    string AverageDailyRevenue,
    BestSalesDay? BestSalesDay,
    string? RevenueChangePercent,
    string RevenueTrend,
    string? TopProductsRevenueSharePercent);

public sealed class AnalyticsProcessingException(
    string message,
    Exception? innerException = null)
    : Exception(message, innerException);

public interface IAnalyticsProcessingClient
{
    Task<SalesInsights> AnalyzeSalesAsync(SalesReport report, CancellationToken cancellationToken);
}
