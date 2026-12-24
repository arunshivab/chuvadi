using Chuvadi.Pim.Internal;

namespace Chuvadi.Pim.Tests;

/// <summary>
/// 0.3.0 (D-529 W5): VTIMEZONE written from the system's zone data. The oracle is TimeZoneInfo itself: the builder reads
/// its own output back and compares local → UTC on many dates either side of every transition, over 30 years.
/// </summary>
public class VTimeZoneBuilderTests
{
    [Theory]
    [InlineData("Asia/Kolkata")]          // no DST
    [InlineData("America/New_York")]
    [InlineData("Europe/London")]
    [InlineData("Europe/Berlin")]
    [InlineData("Australia/Sydney")]      // southern hemisphere
    [InlineData("Pacific/Auckland")]
    [InlineData("America/Sao_Paulo")]     // DST abolished 2019
    [InlineData("Asia/Tehran")]           // DST abolished 2022
    [InlineData("Europe/Dublin")]         // negative DST in the tz database
    [InlineData("America/St_Johns")]      // -03:30
    [InlineData("Asia/Kathmandu")]        // +05:45
    [InlineData("Australia/Lord_Howe")]   // 30-minute DST
    [InlineData("Africa/Casablanca")]     // Ramadan changes
    [InlineData("UTC")]
    public void A_zone_is_written_so_that_it_reads_back_as_the_system_has_it(string tzid)
    {
        foreach (int year in new[] { 2015, 2027 })
        {
            List<string>? lines = VTimeZoneBuilder.TryBuild(tzid, year, out string? problem);
            Assert.True(lines is not null, tzid + " " + year + ": " + problem);
            Assert.Equal("TZID:" + tzid, lines![1]);
        }
    }

    [Fact]
    public void An_unknown_zone_is_refused()
    {
        Assert.Null(VTimeZoneBuilder.TryBuild("Nowhere/Atlantis", 2027, out string? problem));
        Assert.Contains("no time zone", problem);
    }
}
