namespace ServiceCentre.Application.Common;

// Western Indonesia Time (WIB) is a fixed UTC+7 with no daylight saving, so a constant offset
// is enough and avoids depending on the OS time-zone database (missing in slim Docker images).
public static class WibTime
{
    public static readonly TimeSpan Offset = TimeSpan.FromHours(7);

    public static DateTime ToWib(DateTime utc) => DateTime.SpecifyKind(utc + Offset, DateTimeKind.Unspecified);

    public static DateTime StartOfWibDayUtc(DateOnly wibDate) =>
        DateTime.SpecifyKind(wibDate.ToDateTime(TimeOnly.MinValue) - Offset, DateTimeKind.Utc);
}
