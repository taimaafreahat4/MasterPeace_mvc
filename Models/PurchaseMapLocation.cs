using System.Globalization;
using System.Text.Json.Serialization;

namespace StockMind.Models;

public sealed record PurchaseMapPoint(decimal Latitude, decimal Longitude)
{
    [JsonIgnore]
    public string Coordinates => FormattableString.Invariant($"{Latitude:0.######}, {Longitude:0.######}");

    [JsonIgnore]
    public string GoogleMapsUrl => SearchUrl(Coordinates);

    public static string SearchUrl(string query) =>
        "https://www.google.com/maps/search/?api=1&query=" + Uri.EscapeDataString(query);

    public static PurchaseMapPoint? Parse(string? value)
    {
        var parts = value?.Split(',', StringSplitOptions.TrimEntries);
        const NumberStyles style = NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint;
        if (parts?.Length != 2
            || !decimal.TryParse(parts[0], style, CultureInfo.InvariantCulture, out var latitude)
            || !decimal.TryParse(parts[1], style, CultureInfo.InvariantCulture, out var longitude)
            || latitude is < -90 or > 90 || longitude is < -180 or > 180)
            return null;

        return new(decimal.Round(latitude, 6), decimal.Round(longitude, 6));
    }
}

public sealed record PurchaseLocationOption(long Id, string Label, string? Address)
{
    public static PurchaseLocationOption From(long id, string name, bool primary, string? address,
        string? city, string? country)
    {
        var label = Clean(name) ?? (primary ? "Main branch" : $"Branch {id}");
        var parts = new[] { address, city, country }.Select(Clean).OfType<string>()
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        return new(id, label, parts.Length == 0 ? null : string.Join(", ", parts));
    }

    private static string? Clean(string? value) =>
        string.IsNullOrWhiteSpace(value) || value.Contains('@') ? null : value.Trim();
}
