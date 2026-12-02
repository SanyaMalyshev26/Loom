import unittest

from demand_forecast import forecast_week


class DemandForecastTests(unittest.TestCase):
    def test_requires_history_and_nonzero_sales(self):
        self.assertIsNone(forecast_week([3] * 11))
        self.assertIsNone(forecast_week([0] * 12))

    def test_learns_alternating_synthetic_series(self):
        forecast = forecast_week([20, 40] * 8)
        self.assertEqual(forecast.expectedUnits, 20)
        self.assertEqual(forecast.modelMae, 0)
        self.assertEqual(forecast.baselineMae, 20)

    def test_baseline_can_outperform_model(self):
        forecast = forecast_week([20, 40] * 6 + [40] * 4)
        self.assertGreater(forecast.modelMae, forecast.baselineMae)
