using M29.Client.ViewModels;
using M29.Contracts;

namespace M29.Client.Tests;

public class BudgetTextTests
{
    [Theory]
    [InlineData(27, 24d, 100d)]
    [InlineData(12, 60d, 20d)]
    public void Percent_is_reported_over_budget_capped_at_100(decimal reported, double budget, double expected) =>
        Assert.Equal(expected, BudgetText.Percent(new JobHoursDto(1, reported, null, 0, (decimal)budget, BudgetLevel.None)));

    [Fact]
    public void Percent_is_null_without_budget()
    {
        Assert.Null(BudgetText.Percent(null));
        Assert.Null(BudgetText.Percent(new JobHoursDto(1, 5, null, 0, null, BudgetLevel.None)));
        Assert.Null(BudgetText.Percent(new JobHoursDto(1, 5, null, 0, 0, BudgetLevel.None)));
    }
}
