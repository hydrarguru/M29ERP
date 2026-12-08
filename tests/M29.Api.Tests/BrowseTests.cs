using System.Net;
using System.Net.Http.Json;
using M29.Api.Files;
using M29.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace M29.Api.Tests;

public class BrowseTests(ApiFixture fixture) : ApiTest(fixture)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 4, 5, 6];

    private static async Task<List<StorageItemDto>> BrowseAsync(HttpClient client, string path) =>
        (await client.GetFromJsonAsync<List<StorageItemDto>>($"/api/browse?path={Uri.EscapeDataString(path)}", Ct))!;

    [Fact]
    public async Task Employee_walks_from_the_root_down_to_a_job_file_and_downloads_it()
    {
        var client = await Fixture.LoginAsEmployeeAsync();
        var job = await FileTests.CreateJobAsync(client, "Bläddra AB", "Tak");
        await FileTests.UploadAsync(client, job.Id, "images", "tak.png", Png);
        var customer = (await client.GetFromJsonAsync<CustomerDto>($"/api/customers/{job.CustomerId}", Ct))!;

        var customerFolder = FolderNames.Customer(customer.Number, customer.Name);
        Assert.Contains(await BrowseAsync(client, ""), i => i.IsFolder && i.Name == customerFolder);

        var jobFolder = $"{customerFolder}/{FolderNames.Job(job.Number, job.Title)}";
        var subfolders = (await BrowseAsync(client, jobFolder)).Where(i => i.IsFolder).ToList();
        var imagesFolder = await FirstContainingAsync(client, jobFolder, subfolders, "tak.png");

        var download = await client.GetAsync($"/api/browse/file?path={Uri.EscapeDataString($"{imagesFolder}/tak.png")}", Ct);
        Assert.Equal(Png, await download.Content.ReadAsByteArrayAsync(Ct));
        Assert.Equal("attachment", download.Content.Headers.ContentDisposition!.DispositionType);
    }

    private static async Task<string> FirstContainingAsync(HttpClient client, string parent, List<StorageItemDto> folders, string fileName)
    {
        foreach (var folder in folders)
        {
            var path = $"{parent}/{folder.Name}";
            if ((await BrowseAsync(client, path)).Any(i => !i.IsFolder && i.Name == fileName)) return path;
        }

        throw new Xunit.Sdk.XunitException($"{fileName} not found under {parent}.");
    }

    [Theory]
    [InlineData("..")]
    [InlineData("a/../..")]
    [InlineData("a\\b")]
    [InlineData("./a")]
    public async Task Paths_outside_the_root_are_refused(string path)
    {
        var client = await Fixture.LoginAsEmployeeAsync();

        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync($"/api/browse?path={Uri.EscapeDataString(path)}", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync($"/api/browse/file?path={Uri.EscapeDataString(path)}", Ct)).StatusCode);
    }

    [Fact]
    public async Task Missing_file_is_404()
    {
        var client = await Fixture.LoginAsEmployeeAsync();

        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/browse/file?path=finns-inte.txt", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/browse/file?path=", Ct)).StatusCode);
    }

    [Fact]
    public async Task Requires_login() =>
        Assert.Equal(HttpStatusCode.Unauthorized, (await Fixture.CreateClient().GetAsync("/api/browse", Ct)).StatusCode);

    [Fact]
    public async Task Store_failure_returns_502()
    {
        var client = await Fixture.LoginAsync(ApiFixture.AdminUsername, ApiFixture.AdminPassword, services =>
            services.Replace(ServiceDescriptor.Singleton<IFileStore>(new FailingFileStore())));

        Assert.Equal(HttpStatusCode.BadGateway, (await client.GetAsync("/api/browse", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadGateway, (await client.GetAsync("/api/browse/file?path=a.txt", Ct)).StatusCode);
    }
}
