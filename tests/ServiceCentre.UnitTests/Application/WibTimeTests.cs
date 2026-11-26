using ServiceCentre.Application.Common;
using Shouldly;

namespace ServiceCentre.UnitTests.Application;

public class WibTimeTests
{
    [Fact]
    public void ToWib_adds_seven_hours_across_midnight() =>
        WibTime.ToWib(new DateTime(2026, 3, 1, 17, 30, 0, DateTimeKind.Utc)).Date.ShouldBe(new DateTime(2026, 3, 2));

    [Fact]
    public void StartOfWibDayUtc_is_17_00_utc_of_previous_day()
    {
        var start = WibTime.StartOfWibDayUtc(new DateOnly(2026, 3, 2));

        start.ShouldBe(new DateTime(2026, 3, 1, 17, 0, 0, DateTimeKind.Utc));
        start.Kind.ShouldBe(DateTimeKind.Utc);
    }
}
