namespace StockMind.Services;

public sealed class DemandForecastOptions
{
    public int HistoryDays { get; set; } = 365;
    public int MinimumHistoryDays { get; set; } = 28;
    public int MinimumDeliveredUnits90 { get; set; } = 10;
    public int HalfLifeDays { get; set; } = 14;
    public decimal MaximumTrendPercent { get; set; } = 30;
    public decimal MaximumSeasonalityPercent { get; set; } = 50;
    public int TrendFadeDays { get; set; } = 60;
    public int SafetyDays { get; set; } = 5;
}

public sealed record ForecastDailyObservation(DateOnly Day, int Units, bool? InStock = null);
public sealed record ForecastPeriodEstimate(int Days, int Low, int Expected, int High);
public sealed record ForecastFutureDay(DateOnly Day, double Low, double Expected, double High);
public sealed record ForecastMonthEstimate(DateOnly MonthStart, int Expected);
public sealed record ForecastDriver(string Name, string Detail, double Factor, bool Applied);
public sealed record ForecastFactorSelection(bool Trend, bool Weekday, bool Seasonality);
public sealed record ForecastStatisticalResult(
    double DailyRate, string Model, string Confidence, string ConfidenceReason,
    double? Wape, double? Bias, double TrendFactor, bool WeekdayApplied,
    bool SeasonalityApplied, bool StockOutAdjusted, IReadOnlyList<ForecastPeriodEstimate> Periods,
    IReadOnlyList<ForecastFutureDay> FutureDays,
    IReadOnlyList<ForecastDriver> Drivers, IReadOnlyList<ForecastDailyObservation> History)
{
    public IReadOnlyList<ForecastMonthEstimate> Next12Months { get; init; } = [];
}

/// <summary>Transparent, deterministic forecasts from local-calendar daily delivered units.</summary>
public static class DemandForecastMath
{
    private static readonly int[] Horizons = [7, 30, 60, 90];

    public static ForecastStatisticalResult? Calculate(IReadOnlyList<ForecastDailyObservation> observations,
        DateOnly today, DemandForecastOptions options, ForecastFactorSelection? factors = null)
    {
        var history = observations.Where(x => x.Day < today).OrderBy(x => x.Day)
            .TakeLast(options.HistoryDays).ToArray();
        if (history.Length < options.MinimumHistoryDays ||
            history.Where(x => x.Day >= today.AddDays(-90)).Sum(x => x.Units) < options.MinimumDeliveredUnits90)
            return null;
        var clean = Winsorize(history);
        var baseRate = WeightedRate(clean, options.HalfLifeDays);
        if (baseRate <= 0) return null;
        var trend = Trend(clean, options);
        var weekday = Weekdays(clean);
        var month = Months(clean, options);
        var candidateErrors = new List<(string Name, double Wape, double Bias)>();
        foreach (var candidate in new[] { "base", "trend", "calendar", "naive" })
        {
            var error = Backtest(clean, candidate, options);
            if (error is { } e) candidateErrors.Add((candidate, e.Wape, e.Bias));
        }
        if (factors is not null)
        {
            var customError = Backtest(clean, "custom", options, factors);
            if (customError is { } e) candidateErrors.Add(("custom", e.Wape, e.Bias));
        }
        var winner = candidateErrors.Where(x => x.Name != "naive")
            .OrderBy(x => x.Wape).ThenBy(x => x.Name == "base" ? 0 : x.Name == "trend" ? 1 : 2).FirstOrDefault();
        var naive = candidateErrors.FirstOrDefault(x => x.Name == "naive");
        var model = winner.Name ?? "base";
        if (naive.Name is not null && naive.Wape <= winner.Wape + .03) model = "naive";
        else if (candidateErrors.FirstOrDefault(x => x.Name == "base") is { Name: not null } simpler
                 && simpler.Wape <= winner.Wape + .03) model = "base";
        else if (model == "calendar" && candidateErrors.FirstOrDefault(x => x.Name == "trend") is { Name: not null } mid
                 && mid.Wape <= winner.Wape + .03) model = "trend";
        if (factors is not null) model = "custom";
        var selectedError = candidateErrors.FirstOrDefault(x => x.Name == model);
        var chosenWape = selectedError.Name is null ? (double?)null : selectedError.Wape;
        var chosenBias = selectedError.Name is null ? (double?)null : selectedError.Bias;
        var periodValues = Horizons.Select(days => Forecast(clean, today, days, model, options, chosenWape, factors)).ToArray();
        var totalUnits = history.Sum(x => x.Units);
        var knownAvailability = history.Count(x => x.InStock.HasValue);
        var inStock = history.Count(x => x.InStock == true);
        var confidence = history.Length >= 90 && totalUnits >= 60 && knownAvailability == history.Length
            && inStock >= .9 * history.Length && chosenWape is <= .25 ? "High"
            : history.Length >= 28 && totalUnits >= 20 && chosenWape is <= .5 ? "Medium" : "Low";
        var confidenceReason = knownAvailability < history.Length
            ? "Historical stock availability is incomplete; stock-out correction was not applied."
            : chosenWape is null ? "There are too few past windows to measure forecast accuracy."
            : $"{history.Length} local days, {totalUnits} delivered units; backtest error {chosenWape.Value:P0}.";
        var trendApplied = factors is not null ? factors.Trend && trend != 1 : model is "trend" or "calendar" && trend != 1;
        var weekdayApplied = weekday is not null && (factors?.Weekday ?? model == "calendar");
        var seasonalityApplied = month is not null && (factors?.Seasonality ?? model == "calendar");
        var selectedTrend = trendApplied ? trend : 1;
        var drivers = new List<ForecastDriver> {
            new("Base pace", knownAvailability == history.Length
                ? $"{baseRate:0.##} units per in-stock day"
                : $"{baseRate:0.##} units per recorded day; stock-out days could not be identified.", 1, true),
            new("Trend", selectedTrend == 1 ? "Not applied: no reliable change or simpler model performed better." : $"Recent selling pace changed by {(selectedTrend-1):+0%;-0%}.", selectedTrend, selectedTrend != 1),
            new("Weekday", weekdayApplied ? "Weekday pattern estimated from at least eight weeks of sales." : "Not applied: insufficient history or excluded by your choice.", 1, weekdayApplied),
            new("Seasonality", seasonalityApplied
                ? $"Monthly pattern estimated from at least twelve months and capped at ±{options.MaximumSeasonalityPercent}%."
                : "Not applied: insufficient history or excluded by your choice.", 1, seasonalityApplied),
            new("Stock-out adjustment", knownAvailability == history.Length ? $"Excluded {history.Length-inStock} days without stock." : "Not applied: historical stock availability is incomplete.", 1, knownAvailability == history.Length),
            new("Events and promotions", "Not applied: no verified event or promotion history is available.", 1, false)
        };
        var future = Enumerable.Range(0,90).Select(day => {
            var expected = ForecastMean(clean, today, day+1, model, options, factors)
                - (day == 0 ? 0 : ForecastMean(clean, today, day, model, options, factors));
            var band = 1.28 * Math.Sqrt(Math.Max(1,expected*Math.Max(1,clean.TakeLast(90).Average(x => x.Units)/Math.Max(.1,baseRate))));
            return new ForecastFutureDay(today.AddDays(day), Math.Max(0,expected-band),expected,expected+band);
        }).ToArray();
        var firstFullMonth = new DateOnly(today.Year, today.Month, 1).AddMonths(1);
        var next12Months = Enumerable.Range(0, 12).Select(offset =>
        {
            var monthStart = firstFullMonth.AddMonths(offset);
            var daysInMonth = DateTime.DaysInMonth(monthStart.Year, monthStart.Month);
            var expectedUnits = ForecastMean(clean, monthStart, daysInMonth, model, options, factors,
                leadDays: monthStart.DayNumber - today.DayNumber);
            var roundedUnits = (int)Math.Clamp(Math.Round(expectedUnits, MidpointRounding.AwayFromZero), 0, 1_000_000);
            return new ForecastMonthEstimate(monthStart, roundedUnits);
        }).ToArray();
        return new(baseRate, model, confidence, confidenceReason, chosenWape, chosenBias, selectedTrend,
            weekdayApplied, seasonalityApplied,
            knownAvailability == history.Length, periodValues, future, drivers, history)
        {
            Next12Months = next12Months
        };
    }

    private static ForecastDailyObservation[] Winsorize(IReadOnlyList<ForecastDailyObservation> data)
    {
        var values = data.Where(x => x.InStock != false).Select(x => x.Units).Order().ToArray();
        var median = Quantile(values.Select(x => (double)x).ToArray(), .5);
        var deviations = values.Select(x => Math.Abs(x-median)).Order().ToArray();
        var mad = Quantile(deviations, .5);
        var cap = Math.Max(1, median + Math.Max(3, 3 * 1.4826 * mad));
        return data.Select(x => x with { Units = (int)Math.Min(x.Units, Math.Ceiling(cap)) }).ToArray();
    }

    private static double WeightedRate(IReadOnlyList<ForecastDailyObservation> data, int halfLife)
    {
        if (data.Count == 0) return 0;
        var last = data[^1].Day.DayNumber;
        double weighted = 0, weightTotal = 0;
        foreach (var row in data.Where(x => x.InStock != false))
        {
            var weight = Math.Pow(.5, (last-row.Day.DayNumber)/(double)Math.Max(1, halfLife));
            weighted += row.Units * weight;
            weightTotal += weight;
        }
        return weightTotal == 0 ? 0 : weighted/weightTotal;
    }

    private static double Trend(IReadOnlyList<ForecastDailyObservation> data, DemandForecastOptions options)
    {
        if (data.Count < 56) return 1;
        var recent = data.TakeLast(28).Where(x => x.InStock != false).ToArray();
        var previous = data.Skip(data.Count-56).Take(28).Where(x => x.InStock != false).ToArray();
        if (recent.Length < 20 || previous.Length < 20) return 1;
        var now = recent.Sum(x => x.Units)/(double)recent.Length;
        var before = previous.Sum(x => x.Units)/(double)previous.Length;
        if (before <= 0) return 1;
        var noise = 2 * Math.Sqrt(Math.Max(1, recent.Sum(x => x.Units)+previous.Sum(x => x.Units)));
        if (Math.Abs(now*28-before*28) < noise) return 1;
        return 1 + Math.Clamp(now/before-1, -(double)options.MaximumTrendPercent/100, (double)options.MaximumTrendPercent/100);
    }

    private static double[]? Weekdays(IReadOnlyList<ForecastDailyObservation> data)
    {
        if (data.Count < 56) return null;
        var sample = data.TakeLast(56).Where(x => x.InStock != false).ToArray();
        if (sample.Length < 42) return null;
        var overall = sample.Average(x => x.Units);
        if (overall <= 0) return null;
        var factors = Enumerable.Range(0,7).Select(day => {
            var rows = sample.Where(x => (int)x.Day.DayOfWeek == day).ToArray();
            return rows.Length < 6 ? 1 : (rows.Sum(x => x.Units)+7*overall)/(rows.Length+7)/overall;
        }).ToArray();
        var mean = factors.Average();
        return factors.Select(x => x/mean).ToArray();
    }

    private static double[]? Months(IReadOnlyList<ForecastDailyObservation> data, DemandForecastOptions options)
    {
        if (data.Count < 365) return null;
        var available = data.Where(x => x.InStock != false).ToArray();
        if (available.Length < 300) return null;
        var overall = available.Average(x => x.Units);
        if (overall <= 0) return null;
        var seasonalLimit = Math.Clamp((double)options.MaximumSeasonalityPercent / 100, 0, 1);
        return Enumerable.Range(1,12).Select(month => {
            var rows = available.Where(x => x.Day.Month == month).ToArray();
            if (rows.Length < 20) return 1;
            var observedFactor = (rows.Sum(x => x.Units)+30*overall)/(rows.Length+30)/overall;
            return Math.Clamp(observedFactor, 1-seasonalLimit, 1+seasonalLimit);
        }).ToArray();
    }

    private static (double Wape,double Bias)? Backtest(ForecastDailyObservation[] data, string model, DemandForecastOptions options,
        ForecastFactorSelection? factors = null)
    {
        if (data.Length < 56) return null;
        double absolute = 0, signed = 0, actualTotal = 0;
        var windows = 0;
        for (var cut = Math.Max(28, data.Length-126); cut+7 <= data.Length; cut += 7)
        {
            var training = data[..cut];
            var actual = data.Skip(cut).Take(7).Sum(x => x.Units);
            var predicted = ForecastMean(training, data[cut].Day, 7, model, options, factors);
            absolute += Math.Abs(actual-predicted);
            signed += predicted-actual;
            actualTotal += actual;
            windows++;
        }
        return windows < 4 || actualTotal == 0 ? null : (absolute/actualTotal, signed/actualTotal);
    }

    private static ForecastPeriodEstimate Forecast(ForecastDailyObservation[] data, DateOnly start,
        int days, string model, DemandForecastOptions options, double? wape, ForecastFactorSelection? factors = null)
    {
        var expected = Math.Max(0,ForecastMean(data,start,days,model,options,factors));
        var daily = data.TakeLast(Math.Min(90,data.Length)).Select(x => (double)x.Units).ToArray();
        var mean = daily.Average();
        var variance = daily.Length < 2 ? mean : daily.Sum(x => Math.Pow(x-mean,2))/(daily.Length-1);
        var sigma = Math.Sqrt(Math.Max(expected, expected*Math.Max(1,variance/Math.Max(.1,mean))));
        var error = wape is double measured ? measured*expected*.5 : 0;
        var spread = Math.Max(1,1.28*sigma+error);
        var mid = (int)Math.Clamp(Math.Round(expected,MidpointRounding.AwayFromZero),0,1_000_000);
        return new(days,Math.Max(0,(int)Math.Floor(expected-spread)),mid,
            (int)Math.Clamp(Math.Ceiling(expected+spread),mid,1_000_000));
    }

    private static double ForecastMean(ForecastDailyObservation[] data, DateOnly start, int days,
        string model, DemandForecastOptions options, ForecastFactorSelection? factors = null, int leadDays = 0)
    {
        var rate = model == "naive" ? data.TakeLast(28).Where(x => x.InStock != false).DefaultIfEmpty()
            .Average(x => x?.Units ?? 0) : WeightedRate(data,options.HalfLifeDays);
        var trend = factors is not null ? factors.Trend ? Trend(data,options) : 1
            : model is "trend" or "calendar" ? Trend(data,options) : 1;
        var weekday = factors is not null ? factors.Weekday ? Weekdays(data) : null
            : model == "calendar" ? Weekdays(data) : null;
        var month = factors is not null ? factors.Seasonality ? Months(data, options) : null
            : model == "calendar" ? Months(data, options) : null;
        double total = 0;
        for(var day=0;day<days;day++)
        {
            var date=start.AddDays(day);
            var damped = 1+(trend-1)*Math.Exp(-(leadDays+day)/(double)Math.Max(1,options.TrendFadeDays));
            total += rate*damped*(weekday?[(int)date.DayOfWeek]??1)*(month?[date.Month-1]??1);
        }
        return total;
    }

    private static double Quantile(double[] sorted, double p)
    {
        if (sorted.Length == 0) return 0;
        var position=(sorted.Length-1)*p;
        var low=(int)Math.Floor(position);var high=(int)Math.Ceiling(position);
        return sorted[low]+(sorted[high]-sorted[low])*(position-low);
    }
}
