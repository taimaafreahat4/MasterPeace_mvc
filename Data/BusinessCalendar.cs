namespace StockMind.Data;

public sealed class BusinessCalendar(IConfiguration configuration)
{
    private readonly TimeZoneInfo _timeZone = Resolve(configuration["BusinessTimeZone"] ?? "Asia/Amman");

    public DateTime ToLocal(DateTime utc) => TimeZoneInfo.ConvertTimeFromUtc(AsUtc(utc), _timeZone);

    public DateTime ToUtc(DateTime local)
    {
        var unspecified = DateTime.SpecifyKind(local, DateTimeKind.Unspecified);
        return TimeZoneInfo.ConvertTimeToUtc(unspecified, _timeZone);
    }

    public DateTime MonthStart(DateTime utc)
    {
        var local = ToLocal(utc);
        return new DateTime(local.Year, local.Month, 1);
    }

    private static DateTime AsUtc(DateTime value) => value.Kind == DateTimeKind.Utc
        ? value : DateTime.SpecifyKind(value, DateTimeKind.Utc);

    private static TimeZoneInfo Resolve(string zoneId)
    {
        try { return TimeZoneInfo.FindSystemTimeZoneById(zoneId); }
        catch (TimeZoneNotFoundException) when (zoneId.Equals("Asia/Amman", StringComparison.OrdinalIgnoreCase))
        { return TimeZoneInfo.FindSystemTimeZoneById("Jordan Standard Time"); }
    }
}
