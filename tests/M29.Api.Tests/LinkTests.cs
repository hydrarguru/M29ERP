using System.Net;
using System.Net.Http.Json;
using M29.Contracts;

namespace M29.Api.Tests;

public class LinkTests(ApiFixture fixture) : ApiTest(fixture)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Task<HttpResponseMessage> AddAsync(HttpClient client, int jobId, string url, string? description = null) =>
        client.PostAsJsonAsync($"/api/jobs/{jobId}/links", new SaveJobLinkRequest(url, description), Ct);

    private static async Task<List<JobLinkDto>> ListAsync(HttpClient client, int jobId) =>
        (await client.GetFromJsonAsync<List<JobLinkDto>>($"/api/jobs/{jobId}/links", Ct))!;

    [Fact]
    public async Task Adds_lists_and_deletes_link()
    {
        var client = await Fixture.LoginAsEmployeeAsync();
        var job = await FileTests.CreateJobAsync(client);

        var response = await AddAsync(client, job.Id, "https://ritning.example.se/a?b=1", "Ritning");
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var created = (await response.Content.ReadFromJsonAsync<JobLinkDto>(Ct))!;
        Assert.Equal((job.Id, "https://ritning.example.se/a?b=1", "Ritning"), (created.JobId, created.Url, created.Description));
        Assert.Equal(created.Id, Assert.Single(await ListAsync(client, job.Id)).Id);

        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"/api/links/{created.Id}", Ct)).StatusCode);
        Assert.Empty(await ListAsync(client, job.Id));
    }

    [Theory]
    [InlineData("javascript:alert(1)")]
    [InlineData("file:///etc/passwd")]
    [InlineData("/relativ")]
    [InlineData("ftp://x.se")]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Invalid_urls_return_400(string url)
    {
        var client = await Fixture.LoginAsEmployeeAsync();
        var job = await FileTests.CreateJobAsync(client);
        Assert.Equal(HttpStatusCode.BadRequest, (await AddAsync(client, job.Id, url)).StatusCode);
    }

    [Fact]
    public async Task Too_long_url_or_description_returns_400()
    {
        var client = await Fixture.LoginAsEmployeeAsync();
        var job = await FileTests.CreateJobAsync(client);
        Assert.Equal(HttpStatusCode.BadRequest, (await AddAsync(client, job.Id, "https://x.se/" + new string('a', 1988))).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await AddAsync(client, job.Id, "https://x.se/" + new string('a', 1987))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await AddAsync(client, job.Id, "https://x.se", new string('b', 201))).StatusCode);
    }

    [Fact]
    public async Task Description_is_trimmed_and_blank_becomes_null()
    {
        var client = await Fixture.LoginAsEmployeeAsync();
        var job = await FileTests.CreateJobAsync(client);
        await AddAsync(client, job.Id, "  https://a.se  ", "  Ritning  ");
        await AddAsync(client, job.Id, "https://b.se", "   ");
        var links = await ListAsync(client, job.Id);
        Assert.Equal([("https://a.se", "Ritning"), ("https://b.se", null)], links.Select(l => (l.Url, l.Description)));
    }

    [Fact]
    public async Task Unknown_job_or_link_returns_404()
    {
        var client = await Fixture.LoginAsEmployeeAsync();
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/jobs/9999/links", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await AddAsync(client, 9999, "https://a.se")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.DeleteAsync("/api/links/9999", Ct)).StatusCode);
    }

    [Fact]
    public async Task Links_are_per_job()
    {
        var client = await Fixture.LoginAsEmployeeAsync();
        var first = await FileTests.CreateJobAsync(client, "Första AB", "A");
        var second = await FileTests.CreateJobAsync(client, "Andra AB", "B");
        await AddAsync(client, first.Id, "https://a.se");
        Assert.Empty(await ListAsync(client, second.Id));
    }
}
