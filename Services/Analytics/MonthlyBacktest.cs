namespace Loom.Services.Analytics;

public sealed record MonthCheck(DateOnly AsOf, DateOnly Month, decimal Actual,
    decimal Ridge, decimal Weekly, decimal FourWeeks)
{
    public decimal RidgeError => Math.Abs(Ridge - Actual);
    public decimal FourWeeksError => Math.Abs(FourWeeks - Actual);
    public decimal WeeklyError => Math.Abs(Weekly - Actual);
}

public sealed record ForecastErrors(decimal Mae, decimal? Wape);

public sealed record MonthlyBacktest(IReadOnlyList<MonthCheck> Months)
{
    public const int Limit = 6;
    public ForecastErrors? Ridge => Measure(m => m.RidgeError);
    public ForecastErrors? FourWeeks => Measure(m => m.FourWeeksError);
    public ForecastErrors? Weekly => Measure(m => m.WeeklyError);

    private ForecastErrors? Measure(Func<MonthCheck, decimal> error)
    {
        if (Months.Count == 0) return null;
        decimal totalError = Months.Sum(error);
        decimal actual = Months.Sum(m => Math.Abs(m.Actual));
        return new(totalError / Months.Count, actual == 0 ? null : 100m * totalError / actual);
    }
}
