using System.Globalization;
using System.Text.RegularExpressions;
using StockMind.Models;

namespace StockMind.Services;

internal static class CustomerCartLanguage
{
    private const string SetVerb = @"\b(?:set|change|update|make|adjust|(?:و)?(?:خل(?:ي|يلي)|عدل|غير)(?:ها|ه|هم)?)\b";
    private const string IncreaseVerb = @"\b(?:increase|raise|increment|(?:و)?(?:زيد|زود|ارفع)(?:ها|ه|هم|لي)?)\b";
    private const string DecreaseVerb = @"\b(?:decrease|reduce|lower|(?:و)?(?:نقص|قلل|خفف)(?:ها|ه|هم|لي)?)\b";
    private const string RemoveVerb = @"\b(?:remove|delete|(?:و)?(?:احذف|حذف|شيل|امسح)(?:ها|ه|هم)?)\b";
    private const string Quantifier = @"(?:invalidquantity|\d+|a|an|one|two|three|four|five|six|seven|eight|nine|ten|zero|صفر|واحده?|وحده|حبه|قطعه|اثنين|اثنتين|اتنين|ثنين|تنتين|ثنتين|حبتين|قطعتين|وحدتين|ثلاثه?|تلاته?|اربعه?|خمسه?|سته?|سبعه?|ثمانيه?|تمانيه?|تسعه?|عشره?)";
    private const string Units = @"(?:pieces?|units?|qty|حبه|حبات|قطع|قطعه|وحده|وحدات|كميه|دفعه|دفعات|lots?)";

    // Keep invalid numbers visibly invalid after punctuation is stripped for product matching.
    internal static string Normalize(string input)
    {
        input = Regex.Replace(input, @"(?<![\p{L}\p{Nd}])[-−]\s*\d+|\d+[.,٫٬]\d+|\d+\s*[%٪]", " invalidquantity ");
        return CustomerProductSearchService.Normalize(string.Concat(input.Select(symbol => char.IsDigit(symbol)
            ? (char)('0' + (int)char.GetNumericValue(symbol)) : symbol)));
    }

    internal static (CustomerCartCommand Command, string Target, int VerbStart, bool Invalid)? Read(
        string query, string addVerb, bool explicitCart, bool favorites)
    {
        var verb = Regex.Match(query, $@"{IncreaseVerb}|{DecreaseVerb}|{RemoveVerb}|{SetVerb}|{addVerb}");
        if (!verb.Success) return null;
        var target = query[(verb.Index + verb.Length)..].Trim();
        var increase = Regex.IsMatch(verb.Value, IncreaseVerb);
        var decrease = Regex.IsMatch(verb.Value, DecreaseVerb);
        var remove = Regex.IsMatch(verb.Value, RemoveVerb);
        var leadingQuantity = Regex.Match(target, $@"^(?:(?:{Units}|another|كمان)\s+)?(?<qty>{Quantifier})(?:\s+{Units}\b)?\b");
        var toQuantity = Regex.Match(target, $@"\b(?:to|الي|ل|بمقدار|by)\s*(?<qty>{Quantifier})\b(?:\s+{Units}\b)?");
        var trailingQuantity = Regex.Match(target, $@"\b(?<qty>{Quantifier})(?:\s+{Units})?$");
        var edit = increase || decrease || remove || Regex.IsMatch(verb.Value, SetVerb) && (toQuantity.Success
            || leadingQuantity.Success || trailingQuantity.Success || Regex.IsMatch(target, @"\b(?:الكميه|كميه|quantity|qty|العدد)\b")
            || explicitCart && !Regex.IsMatch(verb.Value, addVerb));
        if (favorites && (edit || !explicitCart)) return null;
        if (remove && !explicitCart) return null;
        if (!edit && !explicitCart && !Regex.IsMatch(verb.Value, @"\b(?:add|و?(?:اضف|اضيف|ضيف|تضيف)(?:ها|ه|هم|لي)?)\b"))
            return null;

        var countedUnits = Regex.Match(target, $@"\b(?<qty>{Quantifier})\s+{Units}\b");
        var number = edit
            ? toQuantity.Success ? toQuantity : countedUnits.Success ? countedUnits : leadingQuantity.Success ? leadingQuantity : trailingQuantity
            : leadingQuantity.Success ? leadingQuantity : countedUnits;
        if (remove && !number.Success) return (new("set", 0, true), target, verb.Index, false);
        var mode = edit && toQuantity.Success && Regex.IsMatch(toQuantity.Value, @"^(?:to|الي|ل)") ? "set"
            : decrease || remove ? "decrease" : increase || !edit ? "increase" : "set";
        int? quantity = number.Success ? ReadQuantity(number.Groups["qty"].Value) : null;
        if (number.Success)
        {
            var remainder = target[(number.Index + number.Length)..];
            if (Regex.IsMatch(remainder, $@"^\s*{Quantifier}\b|\b(?:or|او|and|و)\s*{Quantifier}\b"))
                return (new(mode, quantity, edit), target, verb.Index, true);
            target = target.Remove(number.Index, number.Length);
            if (mode == "set" && toQuantity.Success)
                target = Regex.Replace(target, $@"\b(?:from|من)\s+{Quantifier}\b(?:\s+{Units}\b)?", " ");
        }
        var invalid = (edit || number.Success) && (quantity is null || quantity < 0 || mode != "set" && quantity == 0);
        return (new(mode, quantity, edit), target, verb.Index, invalid);
    }

    private static int? ReadQuantity(string number)
    {
        if (int.TryParse(number, NumberStyles.None, CultureInfo.InvariantCulture, out var value)) return value;
        return number switch
        {
            "zero" or "صفر" => 0,
            "a" or "an" or "one" or "واحد" or "واحده" or "وحده" or "حبه" or "قطعه" => 1,
            "two" or "اثنين" or "اثنتين" or "اتنين" or "ثنين" or "تنتين" or "ثنتين" or "حبتين" or "قطعتين" or "وحدتين" => 2,
            "three" or "ثلاث" or "ثلاثه" or "تلات" or "تلاته" => 3,
            "four" or "اربع" or "اربعه" => 4,
            "five" or "خمس" or "خمسه" => 5,
            "six" or "ست" or "سته" => 6,
            "seven" or "سبع" or "سبعه" => 7,
            "eight" or "ثماني" or "ثمانيه" or "تماني" or "تمانيه" => 8,
            "nine" or "تسع" or "تسعه" => 9,
            "ten" or "عشر" or "عشره" => 10,
            _ => null
        };
    }
}
