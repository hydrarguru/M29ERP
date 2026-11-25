using M29.Contracts;

namespace M29.Api.Tests;

public class TimeBudgetTests
{
    [Theory]
    [InlineData("31.99", BudgetLevel.Ok)]
    [InlineData("32", BudgetLevel.Warning)]
    [InlineData("39.99", BudgetLevel.Warning)]
    [InlineData("40", BudgetLevel.Over)]
    [InlineData("55", BudgetLevel.Over)]
    [InlineData("0", BudgetLevel.Ok)]
    public void Level_boundaries(string reported, string expected) =>
        Assert.Equal(expected, TimeBudget.Level(decimal.Parse(reported, System.Globalization.CultureInfo.InvariantCulture), 40m));

    [Fact]
    public void No_budget_is_none() => Assert.Equal(BudgetLevel.None, TimeBudget.Level(12m, null));

    [Fact]
    public void Zero_budget()
    {
        Assert.Equal(BudgetLevel.Ok, TimeBudget.Level(0m, 0m));
        Assert.Equal(BudgetLevel.Over, TimeBudget.Level(0.25m, 0m));
    }

    [Fact]
    public void Budget_adds_extra_hours()
    {
        Assert.Equal(48m, TimeBudget.Budget(40m, 8m));
        Assert.Null(TimeBudget.Budget(null, 8m));
        Assert.Equal(BudgetLevel.Warning, TimeBudget.Level(40m, TimeBudget.Budget(40m, 8m)));
    }

    [Fact]
    public void Hours_formats_swedish()
    {
        Assert.Equal("7,50 h", TimeBudget.Hours(7.5m));
        Assert.Equal("1\u00A0234,00 h", TimeBudget.Hours(1234m));
    }
}
