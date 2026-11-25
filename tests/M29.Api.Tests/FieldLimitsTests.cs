using M29.Api.Validation;

namespace M29.Api.Tests;

public class FieldLimitsTests
{
    [Fact]
    public void Returns_null_when_all_fields_fit() =>
        Assert.Null(FieldLimits.TooLong(("Name", new string('a', 5), 5), ("Email", null, 3)));

    [Fact]
    public void Names_the_first_field_over_its_limit() =>
        Assert.Equal("Phone is too long (at most 3 characters).",
            FieldLimits.TooLong(("Name", "ok", 5), ("Phone", "abcd", 3), ("Address", "abcdefgh", 2)));

    [Fact]
    public void Counts_trimmed_length() =>
        Assert.Null(FieldLimits.TooLong(("Name", "abc   ", 3)));
}
