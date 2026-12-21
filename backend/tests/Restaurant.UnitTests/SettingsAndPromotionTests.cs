using Restaurant.Domain;

namespace Restaurant.UnitTests;

public sealed class SettingsAndPromotionTests
{
    private static RestaurantSettings Hours(string opens, string closes, DayOfWeek? closed = null)
    {
        var settings = new RestaurantSettings();
        settings.UpdateOperations(0, true, false, "Osu", 60,
            Enum.GetValues<DayOfWeek>().Select(x => new DayHours(x, TimeOnly.Parse(opens), TimeOnly.Parse(closes), x == closed)).ToList());
        return settings;
    }

    [Theory] // 2026-12-20 is a Sunday.
    [InlineData("10:00", "22:00", "2026-12-20T09:59", false)]
    [InlineData("10:00", "22:00", "2026-12-20T10:00", true)]
    [InlineData("10:00", "22:00", "2026-12-20T22:00", false)]
    [InlineData("18:00", "02:00", "2026-12-20T23:30", true)]
    [InlineData("18:00", "02:00", "2026-12-21T01:59", true)]
    [InlineData("18:00", "02:00", "2026-12-21T02:00", false)]
    [InlineData("00:00", "00:00", "2026-12-20T03:00", true)]
    public void OpeningHoursHandleMidnight(string opens, string closes, string at, bool open) =>
        Assert.Equal(open, Hours(opens, closes).IsOpen(DateTime.Parse(at)));

    [Fact]
    public void AClosedDayHasNoTailAfterMidnight() =>
        Assert.False(Hours("18:00", "02:00", DayOfWeek.Sunday).IsOpen(DateTime.Parse("2026-12-21T01:00")));

    [Theory]
    [InlineData(1000, 15, 0, 150)]
    [InlineData(999, 10, 0, 99)]
    [InlineData(999, 10, 1000, 0)]
    public void PromotionsRoundDownAndRespectTheMinimum(long subtotal, int percent, long minimum, long expected)
    {
        var now = DateTimeOffset.UtcNow;
        Assert.Equal(expected, new Promotion("P", percent, minimum, now.AddHours(-1), now.AddHours(1), true).DiscountFor(subtotal, now));
        Assert.Equal(0, new Promotion("P", percent, minimum, now.AddHours(1), now.AddHours(2), true).DiscountFor(subtotal, now));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(91)]
    public void PromotionsCannotMakeAnOrderFree(int percent) => Assert.Throws<ArgumentOutOfRangeException>(() =>
        new Promotion("P", percent, 0, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddDays(1), true));
}
