"""Fit a one-week-ahead regression and compare it with last-week sales."""

from dataclasses import asdict, dataclass
from statistics import mean

MIN_WEEKS = 12
HOLDOUT_WEEKS = 4


@dataclass(frozen=True)
class DemandForecast:
    expectedUnits: int
    testWeeks: int
    modelMae: float
    baselineMae: float


def fit_linear(pairs: list[tuple[int, int]]) -> tuple[float, float]:
    x_mean = mean(x for x, _ in pairs)
    y_mean = mean(y for _, y in pairs)
    variance = sum((x - x_mean) ** 2 for x, _ in pairs)
    covariance = sum((x - x_mean) * (y - y_mean) for x, y in pairs)
    slope = covariance / variance if variance else 0.0
    return y_mean - slope * x_mean, slope


def forecast_week(weeks: list[int]) -> DemandForecast | None:
    if len(weeks) < MIN_WEEKS or sum(value > 0 for value in weeks) < 6:
        return None

    pairs = list(zip(weeks, weeks[1:]))
    training = pairs[:-HOLDOUT_WEEKS]
    holdout = pairs[-HOLDOUT_WEEKS:]
    intercept, slope = fit_linear(training)
    model_mae = mean(abs(max(0, round(intercept + slope * x)) - y) for x, y in holdout)
    baseline_mae = mean(abs(x - y) for x, y in holdout)
    intercept, slope = fit_linear(pairs)
    return DemandForecast(
        expectedUnits=max(0, round(intercept + slope * weeks[-1])),
        testWeeks=HOLDOUT_WEEKS,
        modelMae=round(model_mae, 2),
        baselineMae=round(baseline_mae, 2),
    )


if __name__ == "__main__":
    import json

    demo_weeks = [20, 40] * 8
    print(json.dumps({"data": "synthetic", **asdict(forecast_week(demo_weeks))}, indent=2))
