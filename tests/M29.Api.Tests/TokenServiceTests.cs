using M29.Api.Auth;
using Microsoft.Extensions.Configuration;

namespace M29.Api.Tests;

public class TokenServiceTests
{
    private static IConfiguration Config(string? key) =>
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Jwt:Key"] = key }).Build();

    [Fact]
    public void Short_or_missing_key_is_rejected_with_clear_message()
    {
        var shortKey = Assert.Throws<InvalidOperationException>(() => TokenService.SigningKey(Config("too-short")));
        var missing = Assert.Throws<InvalidOperationException>(() => TokenService.SigningKey(Config(null)));

        Assert.Contains("32", shortKey.Message);
        Assert.Contains("Jwt:Key", missing.Message);
    }

    [Fact]
    public void Key_of_32_bytes_is_accepted() => Assert.NotNull(TokenService.SigningKey(Config(new string('k', 32))));
}
