using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using M29.Api.Files;
using M29.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace M29.Api.Tests;

public class FileTests(ApiFixture fixture) : ApiTest(fixture)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 1, 2, 3];

    internal static async Task<JobDto> CreateJobAsync(HttpClient client, string customerName = "Åkesson & Söner", string title = "Bygg #5")
    {
        var customer = await (await client.PostAsJsonAsync("/api/customers", CustomerTests.Customer(customerName), Ct)).Content.ReadFromJsonAsync<CustomerDto>(Ct);
        var response = await client.PostAsJsonAsync("/api/jobs", new SaveJobRequest(customer!.Id, title, null, null, null, null, null), Ct);
        return (await response.Content.ReadFromJsonAsync<JobDto>(Ct))!;
    }

    internal static Task<HttpResponseMessage> UploadAsync(HttpClient client, int jobId, string folder, string fileName, byte[] content)
    {
        var part = new ByteArrayContent(content);
        part.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        return client.PostAsync($"/api/jobs/{jobId}/files/{folder}", new MultipartFormDataContent { { part, "file", fileName } }, Ct);
    }

    private static async Task<List<FileDto>> ListAsync(HttpClient client, int jobId, string folder) =>
        (await client.GetFromJsonAsync<List<FileDto>>($"/api/jobs/{jobId}/files/{folder}", Ct))!;

    private IFileStore Store => Fixture.Services.GetRequiredService<IFileStore>();

    [Fact]
    public async Task Employee_uploads_lists_downloads_and_deletes()
    {
        var client = await Fixture.LoginAsEmployeeAsync();
        var job = await CreateJobAsync(client);

        var upload = await UploadAsync(client, job.Id, "images", "bild.png", Png);
        Assert.Equal(HttpStatusCode.Created, upload.StatusCode);
        var created = await upload.Content.ReadFromJsonAsync<FileDto>(Ct);
        Assert.Equal(("bild.png", (long)Png.Length), (created!.Name, created.Size));

        Assert.Equal("bild.png", Assert.Single(await ListAsync(client, job.Id, "images")).Name);

        var download = await client.GetAsync($"/api/jobs/{job.Id}/files/images/bild.png", Ct);
        Assert.Equal(Png, await download.Content.ReadAsByteArrayAsync(Ct));
        Assert.Equal("attachment", download.Content.Headers.ContentDisposition!.DispositionType);

        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"/api/jobs/{job.Id}/files/images/bild.png", Ct)).StatusCode);
        Assert.Empty(await ListAsync(client, job.Id, "images"));
    }

    [Fact]
    public async Task Same_name_twice_gets_suffix()
    {
        var client = await Fixture.LoginAsEmployeeAsync();
        var job = await CreateJobAsync(client);
        await UploadAsync(client, job.Id, "images", "bild.png", Png);
        var second = await UploadAsync(client, job.Id, "images", "bild.png", [9, 9]);

        Assert.Equal("bild (2).png", (await second.Content.ReadFromJsonAsync<FileDto>(Ct))!.Name);
        Assert.Equal(Png, await client.GetByteArrayAsync($"/api/jobs/{job.Id}/files/images/bild.png", Ct));
    }

    [Theory]
    [InlineData("images", "tom.png", 0)]
    [InlineData("images", "stor.png", 25 * 1024 * 1024 + 1)]
    [InlineData("images", "a.svg", 5)]
    [InlineData("supplier-offers", "x.exe", 5)]
    [InlineData("offers", "a.pdf", 5)]
    public async Task Upload_rules_return_400(string folder, string name, int length)
    {
        var client = await Fixture.LoginAsEmployeeAsync();
        var job = await CreateJobAsync(client);
        var response = await UploadAsync(client, job.Id, folder, name, new byte[length]);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(await Store.ListAsync($"M29 ERP/1001 Åkesson & Söner/{job.Number} Bygg #5/{FolderNames.Sub(folder)}"));
    }

    [Fact]
    public async Task Path_tricks_are_contained()
    {
        var client = await Fixture.LoginAsEmployeeAsync();
        var job = await CreateJobAsync(client);
        var upload = await UploadAsync(client, job.Id, "images", "../x.png", Png);
        Assert.Equal("x.png", (await upload.Content.ReadFromJsonAsync<FileDto>(Ct))!.Name);

        foreach (var name in new[] { "a%5Cb.png", "..%5Cx.png" })
        {
            Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync($"/api/jobs/{job.Id}/files/images/{name}", Ct)).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await client.DeleteAsync($"/api/jobs/{job.Id}/files/images/{name}", Ct)).StatusCode);
        }

        var jobFolder = $"M29 ERP/1001 Åkesson & Söner/{job.Number} Bygg #5";
        Assert.Equal(["1001 Åkesson & Söner"], (await Store.ListAsync("M29 ERP")).Select(i => i.Name));
        Assert.Equal(5, (await Store.ListAsync(jobFolder)).Count);
        Assert.Equal(["x.png"], (await Store.ListAsync($"{jobFolder}/Bilder")).Select(i => i.Name));

        Assert.Equal("x.png", Assert.Single(await ListAsync(client, job.Id, "images")).Name);
    }

    private sealed class RacingStore(IFileStore inner, string racingFile) : IFileStore
    {
        public Task<bool> PingAsync() => inner.PingAsync();

        private bool _raced;

        public async Task<IReadOnlyList<StoredItem>> ListAsync(string folder)
        {
            var items = await inner.ListAsync(folder);
            if (!_raced && folder.EndsWith("/Bilder"))
            {
                _raced = true;
                await inner.WriteAsync($"{folder}/{racingFile}", new MemoryStream([42]));
            }

            return items;
        }

        public Task EnsureFolderAsync(string folder) => inner.EnsureFolderAsync(folder);

        public Task WriteAsync(string path, Stream content) => inner.WriteAsync(path, content);

        public Task<bool> TryCreateAsync(string path, Stream content) => inner.TryCreateAsync(path, content);

        public Task<Stream?> OpenReadAsync(string path) => inner.OpenReadAsync(path);

        public Task<bool> DeleteAsync(string path) => inner.DeleteAsync(path);
    }

    [Fact]
    public async Task Concurrent_upload_with_same_name_does_not_overwrite()
    {
        var original = Store;
        var client = await Fixture.LoginAsync(ApiFixture.EmployeeUsername, ApiFixture.EmployeePassword);
        var job = await CreateJobAsync(client);
        var raced = await Fixture.LoginAsync(ApiFixture.AdminUsername, ApiFixture.AdminPassword, services =>
            services.Replace(ServiceDescriptor.Singleton<IFileStore>(new RacingStore(original, "bild.png"))));

        var response = await UploadAsync(raced, job.Id, "images", "bild.png", Png);

        Assert.Equal("bild (2).png", (await response.Content.ReadFromJsonAsync<FileDto>(Ct))!.Name);
        await using var kept = await original.OpenReadAsync($"M29 ERP/1001 Åkesson & Söner/{job.Number} Bygg #5/Bilder/bild.png");
        Assert.Equal(42, kept!.ReadByte());
    }

    [Fact]
    public async Task Files_end_up_in_the_job_folder_in_the_store()
    {
        var client = await Fixture.LoginAsEmployeeAsync();
        var job = await CreateJobAsync(client);
        await UploadAsync(client, job.Id, "supplier-offers", "offert.pdf", Png);
        var items = await Store.ListAsync($"M29 ERP/1001 Åkesson & Söner/{job.Number} Bygg #5/Leverantörsofferter");
        Assert.Equal("offert.pdf", Assert.Single(items).Name);
    }

    [Fact]
    public async Task Folder_is_created_on_demand_when_missing()
    {
        var client = await Fixture.LoginAsEmployeeAsync();
        var job = await CreateJobAsync(client);
        Directory.Delete(Path.Combine(Fixture.FilesRoot, "M29 ERP"), true);
        Assert.Equal(HttpStatusCode.Created, (await UploadAsync(client, job.Id, "images", "a.png", Png)).StatusCode);
    }

    [Fact]
    public async Task Unknown_job_folder_or_file_returns_404()
    {
        var client = await Fixture.LoginAsEmployeeAsync();
        var job = await CreateJobAsync(client);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/jobs/9999/files/images", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/jobs/{job.Id}/files/nope", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/jobs/{job.Id}/files/images/saknas.png", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.DeleteAsync($"/api/jobs/{job.Id}/files/images/saknas.png", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await UploadAsync(client, 9999, "images", "a.png", Png)).StatusCode);
    }

    [Fact]
    public async Task Requires_login() =>
        Assert.Equal(HttpStatusCode.Unauthorized, (await Fixture.CreateClient().GetAsync("/api/jobs/1/files/images", Ct)).StatusCode);

    [Fact]
    public async Task Store_failure_returns_502()
    {
        var client = await Fixture.LoginAsync(ApiFixture.AdminUsername, ApiFixture.AdminPassword, services =>
            services.Replace(ServiceDescriptor.Singleton<IFileStore>(new FailingFileStore())));
        var job = await CreateJobAsync(client);
        Assert.Equal(HttpStatusCode.BadGateway, (await client.GetAsync($"/api/jobs/{job.Id}/files/images", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadGateway, (await UploadAsync(client, job.Id, "images", "a.png", Png)).StatusCode);
        Assert.Equal(HttpStatusCode.BadGateway, (await client.GetAsync($"/api/jobs/{job.Id}/files/images/a.png", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadGateway, (await client.DeleteAsync($"/api/jobs/{job.Id}/files/images/a.png", Ct)).StatusCode);
    }

    [Fact]
    public async Task Other_jobs_files_are_not_listed()
    {
        var client = await Fixture.LoginAsEmployeeAsync();
        var first = await CreateJobAsync(client, "Första AB", "A");
        var second = await CreateJobAsync(client, "Andra AB", "B");
        await UploadAsync(client, first.Id, "images", "a.png", Png);
        await UploadAsync(client, second.Id, "images", "b.png", Png);
        Assert.Equal("b.png", Assert.Single(await ListAsync(client, second.Id, "images")).Name);
    }
}
