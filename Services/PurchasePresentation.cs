using System.Globalization;
using StockMind.Models;

namespace StockMind.Services;

public sealed class PurchasePresentation(PurchaseAnalysisReport report, bool arabic)
{
    public string T(string en, string ar) => arabic ? ar : en;
    private FirstPurchaseAssessment Assessment => report.FirstPurchase!;
    private PurchaseDecisionDetails Details => report.Details!;
    public PurchaseSnapshot Snapshot => report.Snapshot!;
    public string Verdict => Title(Snapshot.Verdict, arabic);
    public string PrimaryReason => report.NeedsRefresh
        ? T("This saved analysis used older rules and fields. Review the inputs and run it again for a current recommendation.",
            "هذا التحليل المحفوظ يستخدم قواعد وحقولًا قديمة. راجعي المدخلات وأعيدي التحليل للحصول على توصية محدثة.")
        : Reason(Assessment, arabic);
    public string Pace => PaceLabel(Snapshot.PaceSource, arabic);
    public string? AiExplanation => arabic ? Snapshot.ExplanationArabic : Snapshot.ExplanationEnglish;
    public string Currency(decimal? value) => Money(value, arabic);
    public string Day(DateOnly? date) => Date(date, arabic);
    public string BreakEven => report.BreakEven is decimal units ? Number(units) : T("Cannot recover cost", "لا يمكن استرداد التكلفة");
    public IReadOnlyList<(string Label, string Value, string? Note)> Metrics() =>
    [
        (T("Landed order cost", "إجمالي تكلفة الطلب"), Currency(report.Investment), null),
        (T("Profit per item", "ربح القطعة"), Currency(report.ProfitPerUnit), Percent(report.Margin)),
        (T("Units to recover cost", "قطع لاسترداد التكلفة"), BreakEven,
            report.BreakEven > report.Quantity ? T("Above the planned quantity", "أكثر من الكمية المخططة") : null),
        (T("Days to sell", "أيام البيع"), Number(Details.PlannedSaleDays), Pace)
    ];

    public IReadOnlyList<(string Label, string Value)> QuoteRows() =>
    [
        (T("Product", "المنتج"), report.Analysis.ProductName),
        (T("Planned quantity", "الكمية المخططة"), Number(report.Quantity)),
        (T("Supplier cost per item", "سعر المورّد للقطعة"), Currency(report.Cost)),
        (T("Selling price per item", "سعر بيع القطعة"), Currency(report.Price)),
        (T("Supplier lead time (days)", "مهلة المورّد (أيام)"), Number(report.Scenario?.SupplierLeadTimeDays))
    ];

    public IReadOnlyList<(string Heading, IReadOnlyList<(string Label, string Value)> Rows)> EvidenceSections()
    {
        var d = Details;
        var p = d.Inputs;
        var fit = Assessment.Fit!;
        return new (string, IReadOnlyList<(string, string)>)[]
        {
            (T("What we know about sales", "بيانات المبيعات"), Present(
                (T("Sales pace source", "مصدر وتيرة البيع"), Pace),
                (T("Comparable product", "المنتج المشابه"), Assessment.ComparableProduct),
                (T("Comparable sales in 30 days", "مبيعات المنتج المشابه خلال 30 يومًا"),
                    Assessment.ComparableUnitsSold30Days is int comparable ? Number(comparable) : null),
                (T("Selected comparable product sales", "مبيعات المنتج المشابه المحدد"),
                    fit.Substitute?.DeliveredLast30Days is int substituteSales ? Number(substituteSales) : null))),
            (T("Demand signals", "مؤشرات الطلب"), Present(
                (T("Confirmed customer units", "القطع التي أكدها الزبائن"), Assessment.ConfirmedCustomerUnits is int confirmed ? Number(confirmed) : null),
                (T("Daily traffic", "الزيارات اليومية"), Snapshot.DailyTraffic is int traffic ? Number(traffic) : null))),
            (T("Other sellers' prices", "أسعار البائعين الآخرين"),
                [(d.MarketPrice.HasValue ? T("Comparable price", "السعر المشابه") : "",
                    d.MarketPrice is decimal price ? Currency(price) : T("No comparable offers found.", "لم نجد عروضًا مشابهة."))]),
            (T("Purchase and supplier details", "تفاصيل الشراء والمورّد"), Present(
                (T("Selling location", "موقع البيع"), report.Scenario?.LocationId.HasValue == true ? fit.Location : T("Whole store", "المتجر كله")),
                (T("Category", "الفئة"), report.Analysis.Category?.CategoryName),
                (T("Estimated arrival", "الوصول المتوقع"), Day(Snapshot.CustomerArrival)),
                (T("Needed by", "مطلوب بحلول"), fit.NeededBy is DateOnly needed ? Day(needed) : null),
                (T("Quantity discount applied", "خصم الكمية المطبّق"), p.QuantityDiscountPercent.HasValue ? Percent(Snapshot.Totals.DiscountPercent) : null),
                (T("Supplier rating", "تقييم المورّد"), p.SupplierRating is int rating ? $"{Number(rating)} / 5" : null)))
        }.Where(section => section.Item2.Count > 0).ToArray();

        static IReadOnlyList<(string Label, string Value)> Present(params (string Label, string? Value)[] rows) =>
            rows.Where(r => r.Value is { Length: > 0 }).Select(r => (r.Label, r.Value!)).ToArray();
    }

    public static string Title(PurchaseVerdict verdict, bool ar) => verdict switch
    {
        PurchaseVerdict.Buy => ar ? "اشتري" : "Buy",
        PurchaseVerdict.TrialOrder => ar ? "اطلبي دفعة تجريبية" : "Trial order",
        PurchaseVerdict.Wait => ar ? "اطلبي لاحقًا" : "Wait",
        _ => ar ? "لا تشتري الآن" : "Don't buy now"
    };

    public static string Reason(FirstPurchaseAssessment a, bool ar)
    {
        string T(string en, string arabic) => ar ? arabic : en;
        var d = a.Details!;
        var s = d.Snapshot!;
        var timing = a.Fit!;
        var slow = Number(d.PlannedSaleDays);
        return s.Reason switch
        {
            PurchaseReason.Margin => T($"The full order's net margin of {Percent(d.Economics.MarginPercent)} is below the 10% minimum.",
                $"هامش صافي الربح {Percent(d.Economics.MarginPercent)} أقل من الحد الأدنى البالغ 10%."),
            PurchaseReason.TrialMargin => T("A smaller order would fall below the 10% margin minimum once the shipment costs are allocated.",
                "هامش الطلب الأصغر سينخفض عن الحد الأدنى 10% بعد توزيع تكاليف الشحنة."),
            PurchaseReason.Deadline => T($"The order would reach the customer on {Date(s.CustomerArrival, ar)}, after the deadline of {Date(timing.NeededBy, ar)}.",
                $"سيصل الطلب في {Date(s.CustomerArrival, ar)} بعد الموعد المطلوب في {Date(timing.NeededBy, ar)}."),
            PurchaseReason.Minimum or PurchaseReason.ExistingStock or PurchaseReason.AcceptedStock =>
                T("This saved analysis used older rules and fields. Review the inputs and run it again for a current recommendation.",
                    "هذا التحليل المحفوظ يستخدم قواعد وحقولًا قديمة. راجعي المدخلات وأعيدي التحليل للحصول على توصية محدثة."),
            PurchaseReason.Expiry => T("The product would expire before it has a usable selling window.",
                "ستنتهي صلاحية المنتج قبل أن تتاح فترة مناسبة لبيعه."),
            PurchaseReason.Budget when s.Verdict == PurchaseVerdict.DoNotBuy =>
                T("The planned order exceeds 25% of the entered buying budget.", "تكلفة الطلب المخطط تتجاوز 25% من ميزانية الشراء المدخلة."),
            PurchaseReason.Budget => T($"The full order exceeds 25% of your budget; {Number(s.RecommendedUnits)} units fit within the limit.",
                $"الطلب الكامل يتجاوز 25% من الميزانية، بينما {Number(s.RecommendedUnits)} قطعة تقع ضمن الحد."),
            PurchaseReason.SlowOrder when d.PlannedSaleDays is decimal =>
                T($"At the current pace, the units without customer commitments would take about {slow} days to sell, beyond the {Number(s.SellingDays)}-day selling window.",
                    $"حسب الوتيرة الحالية، تحتاج القطع غير المؤكدة نحو {slow} يومًا للبيع، وهي أطول من فترة البيع البالغة {Number(s.SellingDays)} يومًا."),
            PurchaseReason.SlowOrder => T("The entered demand signals do not support the planned quantity within the selling window.",
                "مؤشرات الطلب المدخلة لا تدعم بيع الكمية المخططة خلال فترة البيع."),
            PurchaseReason.Early => T($"The order can arrive early; plan to order by {Date(s.OrderLaterOn, ar)} to leave a seven-day buffer.",
                $"الطلب سيصل مبكرًا؛ اطلبيه بحلول {Date(s.OrderLaterOn, ar)} مع هامش أمان سبعة أيام."),
            PurchaseReason.MissingDemand => T("There is too little sales evidence to justify ordering now.", "بيانات المبيعات غير كافية لتبرير الطلب الآن."),
            PurchaseReason.Trial => T($"Start with {Number(s.RecommendedUnits)} units while you verify demand and the supplier quote.",
                $"ابدئي بـ {Number(s.RecommendedUnits)} قطعة ريثما تتحققين من الطلب وعرض المورّد."),
            _ => T($"{d.Reasons.Count(f => f.Level == PurchaseFitLevel.Favorable)} of 7 checks support buying {Number(s.RecommendedUnits)} units. Review the remaining warnings below.",
                $"{d.Reasons.Count(f => f.Level == PurchaseFitLevel.Favorable)} من 7 عوامل تدعم شراء {Number(s.RecommendedUnits)} قطعة. راجعي التنبيهات المتبقية أدناه.")
        };
    }

    public IEnumerable<string> SupportingReasons()
    {
        if (Snapshot.Reason != PurchaseReason.Margin && Details.Economics.MarginPercent >= PurchaseDecisionEngine.MinimumMargin)
            yield return T($"Estimated net margin: {Percent(Details.Economics.MarginPercent)}.", $"هامش صافي الربح المتوقع: {Percent(Details.Economics.MarginPercent)}.");
        if (Snapshot.Reason != PurchaseReason.SlowOrder && Details.PlannedSaleDays is > 0)
            yield return T($"About {Number(Details.PlannedSaleDays)} days to sell {Number(Details.UncommittedUnits)} units beyond confirmed demand.",
                $"نحو {Number(Details.PlannedSaleDays)} يومًا لبيع {Number(Details.UncommittedUnits)} قطعة غير مؤكدة.");
        if (Snapshot.OrderLaterOn.HasValue && Snapshot.Reason != PurchaseReason.Early)
            yield return T($"Arrival on {Day(Snapshot.CustomerArrival)} is early; the timing alone would allow ordering by {Day(Snapshot.OrderLaterOn)}.",
                $"الوصول في {Day(Snapshot.CustomerArrival)} مبكر؛ من ناحية التوقيت وحده يمكن الطلب بحلول {Day(Snapshot.OrderLaterOn)}.");
        else if (Snapshot.PaceConflict)
            yield return T("Sales sources differ by more than threefold; verify which source fits this product.", "تقديرات المصادر تختلف بأكثر من ثلاثة أضعاف؛ تحققي من المصدر الأنسب لهذا المنتج.");
    }

    public string Status(PurchaseFitLevel level) => level switch
    {
        PurchaseFitLevel.Favorable => T("Good", "جيد"),
        PurchaseFitLevel.Review => T("Check this", "يحتاج مراجعة"),
        PurchaseFitLevel.Unfavorable => T("Not good", "غير مناسب"),
        _ => T("Not enough info", "بيانات غير كافية")
    };

    public IReadOnlyList<PurchaseFitFactor> Checks()
    {
        var d = Details;
        var s = Snapshot;
        var p = d.Inputs;
        var f = Assessment.Fit!;
        var pace = Number(d.DailyPace, "0.####");
        var market = Currency(d.MarketPrice);
        var area = d.Evidence.Area ?? T("area unavailable", "المنطقة غير محددة");
        var season = f.SeasonStarts.HasValue ? T($"Season: {Day(f.SeasonStarts)} to {Day(f.SeasonEnds)}.", $"الموسم: {Day(f.SeasonStarts)} إلى {Day(f.SeasonEnds)}.") : "";
        return d.Reasons.Where(factor => !report.NeedsRefresh || factor.Label is not ("Stock coverage" or "Stock overlap"))
            .Select(factor => factor.Label switch
        {
            "Net margin" => Set(factor, T("Profit", "الربح"), T($"The full order earns {Currency(d.Economics.NetPerUnit)} per item at a {Percent(d.Economics.MarginPercent)} margin; the minimum is 10%.",
                $"ربح القطعة للطلب الكامل {Currency(d.Economics.NetPerUnit)} بهامش {Percent(d.Economics.MarginPercent)}؛ الحد الأدنى 10%.")),
            "Selling speed" => Set(factor, T("Selling speed", "سرعة البيع"),
                d.DailyPace.HasValue ? T($"{pace} units per day from {Pace}; {Number(d.PlannedSaleDays)} days for the uncommitted units.",
                    $"{pace} قطعة يوميًا وفق {Pace}؛ {Number(d.PlannedSaleDays)} يومًا للقطع غير المؤكدة.")
                    + (s.PaceConflict ? T($" Check this: another source estimates {Number(s.ComparedPace, "0.####")} units per day.", $" راجعي الفرق: مصدر آخر يقدّر {Number(s.ComparedPace, "0.####")} قطعة يوميًا.") : "")
                    : T("There is no daily sales estimate for this product.", "لا يوجد تقدير يومي للمبيعات لهذا المنتج.")),
            "Store inventory" => Set(factor, T("Store inventory", "مخزون المتجر"),
                T("Current store stock is excluded from this purchase recommendation.", "مخزون المتجر الحالي مستبعد من توصية الشراء هذه.")),
            "Trend and season" => Set(factor, T("Season and demand", "الموسم والطلب"),
                T($"Estimated arrival: {Day(s.CustomerArrival)}. {season}", $"الوصول المتوقع: {Day(s.CustomerArrival)}. {season}")),
            "Competition" => Set(factor, T("Other sellers' prices", "أسعار البائعين الآخرين"), d.MarketPrice.HasValue
                ? T($"Comparable selling price: {market}.", $"سعر البيع المشابه: {market}.")
                : T("No comparable offers found.", "لم نجد عروضًا مشابهة.")),
            "Location and channel" => Set(factor, T("Where you sell", "مكان البيع"),
                T($"{Channel(p.Channel, false)} in {area}.", $"{Channel(p.Channel, true)} في {area}.")
                + (s.DailyTraffic is int traffic ? T($" Daily traffic: {Number(traffic)}.", $" عدد الزيارات اليومية: {Number(traffic)}.") : "")
                + (s.ConversionPercent is decimal conversion ? T($" Conversion: {Percent(conversion)}{(s.UsesDefaultConversion ? " (planning assumption)" : "")}.",
                    $" نسبة التحويل: {Percent(conversion)}{(s.UsesDefaultConversion ? " (افتراض للتخطيط)" : "")}.") : "")),
            "Cash exposure" => Set(factor, T("Buying budget", "ميزانية الشراء"), d.Economics.CapitalSharePercent is decimal share
                ? T($"The full order uses {Percent(share)} of your budget; the limit is 25%.", $"الطلب الكامل يستخدم {Percent(share)} من الميزانية؛ الحد 25%.")
                : p.BuyingBudget == 0 ? T("The entered budget is zero.", "الميزانية المدخلة صفر.") : T("No buying budget entered.", "لم تدخلي ميزانية شراء.")),
            _ => Set(factor, T("Product and supplier", "المنتج والمورّد"),
                T($"Expected returns: {Percent(p.ReturnRatePercent)}; supplier rating: {Number(p.SupplierRating)} / 5.",
                  $"المرتجعات المتوقعة: {Percent(p.ReturnRatePercent)}؛ تقييم المورّد: {Number(p.SupplierRating)} / 5."))
        }).ToArray();

        static PurchaseFitFactor Set(PurchaseFitFactor factor, string label, string value) => factor with { Label = label, Detail = value };
    }

    public IReadOnlyList<(string Label, string Value)> MoneyRows()
    {
        var x = Snapshot.Totals;
        var e = x.Economics;
        var result = new List<(string, string)>
        {
            (T("Supplier subtotal after discount", "تكلفة المورّد بعد الخصم"), Currency(x.SupplierSubtotal)),
            (T("Inbound shipping", "شحن الشحنة الواردة"), Currency(e.InboundShipmentCost)),
            (T("Customs", "الجمارك"), Currency(x.Customs)),
            (T("Taxes", "الضرائب"), Currency(x.Taxes)),
            (T("Packaging", "التغليف"), Currency(x.Packaging)),
            (T("Landed order cost", "إجمالي تكلفة الطلب"), Currency(e.UpfrontOrderCost)),
            (T("Landed cost per item", "التكلفة الفعلية للقطعة"), Currency(e.LandedUnitCost)),
            (T("Return reserve per item", "مخصّص المرتجعات للقطعة"), Currency(e.ReturnReservePerUnit)),
            (T("Total return reserve", "إجمالي مخصّص المرتجعات"), Currency(x.TotalReturnReserve))
        };
        if (Details.Inputs.Channel == PurchaseChannel.StockMind)
        {
            result.Add((T("Platform commission per sale", "عمولة المنصة على القطعة"), Currency(e.PlatformFeePerUnit)));
            result.Add((T("Delivery cost per sale", "تكلفة توصيل القطعة"), Currency(e.DeliveryPerUnit)));
        }
        result.Add((T("Revenue if all sell", "الإيراد عند بيع الكمية كاملة"), Currency(x.Revenue)));
        result.Add((T("Net profit if all sell", "صافي الربح عند بيع الكمية كاملة"), Currency(x.FullProfit)));
        return result;
    }

    public IReadOnlyList<string> NextSteps() => Snapshot switch
    {
        { Reason: PurchaseReason.Margin or PurchaseReason.TrialMargin } =>
            [T("Renegotiate the supplier price or review the selling price, then run a fresh analysis.", "تفاوضي على سعر المورّد أو راجعي سعر البيع، ثم أعيدي التحليل.")],
        { Verdict: PurchaseVerdict.Wait } =>
            [T($"Confirm the lead time and plan to order by {Day(Snapshot.OrderLaterOn)}.", $"أكّدي مهلة التوريد وخططي للطلب بحلول {Day(Snapshot.OrderLaterOn)}.")],
        { Verdict: PurchaseVerdict.TrialOrder } =>
            [T("Review the smaller quantity and confirm the revised shipment cost before ordering.", "راجعي الكمية الأصغر وأكّدي تكلفة الشحن الجديدة قبل الطلب.")],
        { Verdict: PurchaseVerdict.Buy } =>
            [T("Confirm the supplier quote and delivery date, then track the actual results.", "أكّدي عرض المورّد وتاريخ التسليم ثم سجّلي النتائج الفعلية.")],
        _ => [T("Update the missing or conflicting inputs and review the quote again.", "حدّثي المدخلات الناقصة أو المتعارضة وراجعي العرض مرة ثانية.")]
    };

    public static string Channel(PurchaseChannel? value, bool ar) => value == PurchaseChannel.StockMind
        ? ar ? "عبر ستوك مايند" : "Online on StockMind" : ar ? "متجر فعلي" : "Physical shop";

    public static string PaceLabel(PurchasePaceSource source, bool ar) => source switch
    {
        PurchasePaceSource.Equivalent => ar ? "تسليمات المنتج البديل" : "recorded equivalent-product deliveries",
        PurchasePaceSource.Category => ar ? "تسليمات الفئة في النطاق المختار" : "recorded category deliveries in the selected scope",
        PurchasePaceSource.Comparable => ar ? "المبيعات المشابهة التي أدخلتيها" : "comparable sales you entered",
        PurchasePaceSource.Traffic => ar ? "عدد الزيارات ونسبة التحويل المقدّرة" : "traffic and estimated conversion",
        _ => ar ? "بيانات غير كافية" : "Not enough information"
    };

    public static string Money(decimal? value, bool ar) => value is null ? "—"
        : ar ? $"{Format(value.Value, "N2")} دينار أردني" : $"JOD {Format(value.Value, "N2")}";
    public static string Number(decimal? value, string format = "N0") => value.HasValue ? Format(value.Value, format) : "—";
    public static string Percent(decimal? value) => value.HasValue ? Format(value.Value, "N1") + "%" : "—";
    public static string Date(DateOnly? value, bool ar) => value?.ToString("d MMM yyyy",
        ar ? CultureInfo.GetCultureInfo("ar-JO") : CultureInfo.InvariantCulture) ?? "—";
    private static string Format(decimal value, string format) => value.ToString(format, CultureInfo.InvariantCulture);
}
