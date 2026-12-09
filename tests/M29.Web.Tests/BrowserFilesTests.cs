using M29.Web.Services;

namespace M29.Web.Tests;

public class BrowserFilesTests
{
    [Fact]
    public async Task Small_stream_is_read_completely()
    {
        var content = await BrowserFiles.ReadLimitedAsync(new MemoryStream([1, 2, 3]), 10);

        Assert.Equal([1, 2, 3], content);
    }

    [Fact]
    public async Task Stream_exactly_at_the_limit_is_not_longer_than_the_limit()
    {
        var content = await BrowserFiles.ReadLimitedAsync(new MemoryStream(new byte[100_000]), 100_000);

        Assert.Equal(100_000, content.Length);
    }

    [Fact]
    public async Task Stream_over_the_limit_is_cut_just_past_it_so_the_caller_can_reject_it()
    {
        var content = await BrowserFiles.ReadLimitedAsync(new MemoryStream(new byte[1_000_000]), 100_000);

        Assert.True(content.Length > 100_000);
        Assert.True(content.Length < 1_000_000);
    }
}
