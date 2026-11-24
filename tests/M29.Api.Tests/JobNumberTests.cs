using M29.Api.Jobs;

namespace M29.Api.Tests;

public class JobNumberTests
{
    [Fact]
    public void Format_pads_seq_to_two_digits() => Assert.Equal("1042-2611-01", JobNumber.Format(1042, "2611", 1));

    [Fact]
    public void Format_keeps_three_digit_seq() => Assert.Equal("1042-2611-100", JobNumber.Format(1042, "2611", 100));

    [Fact]
    public void YearMonth_uses_swedish_time()
    {
        Assert.Equal("2611", JobNumber.YearMonth(new DateTimeOffset(2026, 11, 30, 22, 30, 0, TimeSpan.Zero)));
        Assert.Equal("2612", JobNumber.YearMonth(new DateTimeOffset(2026, 11, 30, 23, 30, 0, TimeSpan.Zero)));
    }

    [Fact]
    public void YearMonth_handles_summer_time()
    {
        Assert.Equal("2606", JobNumber.YearMonth(new DateTimeOffset(2026, 6, 30, 21, 30, 0, TimeSpan.Zero)));
        Assert.Equal("2607", JobNumber.YearMonth(new DateTimeOffset(2026, 6, 30, 22, 30, 0, TimeSpan.Zero)));
    }
}
