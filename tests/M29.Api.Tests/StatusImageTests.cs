using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using M29.Api.Files;
using M29.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using static M29.Api.Tests.TimeEntryTests;

namespace M29.Api.Tests;

public class StatusImageTests(ApiFixture fixture) : ApiTest(fixture)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 1, 2, 3];

    private static Task<HttpResponseMessage> UploadAsync(HttpClient client, int entryId, string fileName, byte[] content)
    {
        var part = new ByteArrayContent(content);
        part.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        return client.PostAsync($"/api/status-entries/{entryId}/images", new MultipartFormDataContent { { part, "file", fileName } }, Ct);
    }

    private static async Task<StatusEntryDto> ReloadAsync(HttpClient client, StatusEntryDto entry) =>
        (await client.GetFromJsonAsync<List<StatusEntryDto>>($"/api/jobs/{entry.JobId}/status-entries", Ct))!.Single(e => e.Id == entry.Id);

    private string[] FilesOnDisk() =>
        Directory.EnumerateFiles(Fixture.FilesRoot, "*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(Fixture.FilesRoot, f)).Order().ToArray();

    private async Task<(HttpClient Admin, JobDto Job, StatusEntryDto Entry)> SetupAsync()
    {
        var admin = await Fixture.LoginAsAdminAsync();
        var job = await CreateJobAsync(admin);
        return (admin, job, await StatusEntryTests.AddAsync(admin, job.Id));
    }

    [Fact]
    public async Task Upload_stores_file_under_reports_images_and_lists_it_on_the_entry()
    {
        var (admin, job, entry) = await SetupAsync();

        var response = await UploadAsync(admin, entry.Id, "vägg.png", Png);

        var created = await response.Content.ReadFromJsonAsync<FileDto>(Ct);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal(($"{entry.Id}-vägg.png", (long)Png.Length), (created!.Name, created.Size));
        Assert.Equal([$"{entry.Id}-vägg.png"], (await ReloadAsync(admin, entry)).Images);
        Assert.EndsWith($"{job.Number} Mässmonter/Rapporter/Bilder/{entry.Id}-vägg.png", Assert.Single(FilesOnDisk()));
    }

    [Fact]
    public async Task Download_returns_bytes_and_delete_removes_file_and_row()
    {
        var (admin, _, entry) = await SetupAsync();
        var name = (await (await UploadAsync(admin, entry.Id, "a.png", Png)).Content.ReadFromJsonAsync<FileDto>(Ct))!.Name;

        var download = await admin.GetAsync($"/api/status-entries/{entry.Id}/images/{Uri.EscapeDataString(name)}", Ct);
        var delete = await admin.DeleteAsync($"/api/status-entries/{entry.Id}/images/{Uri.EscapeDataString(name)}", Ct);
        var again = await admin.DeleteAsync($"/api/status-entries/{entry.Id}/images/{Uri.EscapeDataString(name)}", Ct);

        Assert.Equal(Png, await download.Content.ReadAsByteArrayAsync(Ct));
        Assert.Equal(HttpStatusCode.NoContent, delete.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, again.StatusCode);
        Assert.Empty((await ReloadAsync(admin, entry)).Images);
        Assert.Empty(FilesOnDisk());
    }

    [Fact]
    public async Task Wrong_type_empty_or_oversize_is_400_and_nothing_stored()
    {
        var (admin, _, entry) = await SetupAsync();

        var responses = new[]
        {
            await UploadAsync(admin, entry.Id, "a.svg", Png),
            await UploadAsync(admin, entry.Id, "a.png", []),
            await UploadAsync(admin, entry.Id, "a.png", new byte[FileFolder.MaxBytes + 1]),
        };

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode));
        Assert.Empty(FilesOnDisk());
        Assert.Empty((await ReloadAsync(admin, entry)).Images);
    }

    [Fact]
    public async Task Eleventh_image_is_400()
    {
        var (admin, _, entry) = await SetupAsync();
        for (var i = 1; i <= 10; i++) Assert.Equal(HttpStatusCode.Created, (await UploadAsync(admin, entry.Id, $"{i}.png", Png)).StatusCode);

        var eleventh = await UploadAsync(admin, entry.Id, "11.png", Png);

        Assert.Equal(HttpStatusCode.BadRequest, eleventh.StatusCode);
        Assert.Equal(10, (await ReloadAsync(admin, entry)).Images.Count);
    }

    [Fact]
    public async Task Traversal_names_stay_inside_the_folder()
    {
        var (admin, _, entry) = await SetupAsync();

        var upload = await UploadAsync(admin, entry.Id, "../../x.png", Png);
        var backslash = await UploadAsync(admin, entry.Id, "a\\..\\b.png", Png);
        var get = await admin.GetAsync($"/api/status-entries/{entry.Id}/images/a%5Cb.png", Ct);
        var delete = await admin.DeleteAsync($"/api/status-entries/{entry.Id}/images/..%5Cx.png", Ct);

        Assert.Equal([$"{entry.Id}-b.png", $"{entry.Id}-x.png"], (await ReloadAsync(admin, entry)).Images.Order());
        Assert.Equal(HttpStatusCode.Created, upload.StatusCode);
        Assert.Equal(HttpStatusCode.Created, backslash.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, get.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, delete.StatusCode);
        Assert.All(FilesOnDisk(), f => Assert.Contains("Rapporter/Bilder/", f));
    }

    [Fact]
    public async Task Same_name_twice_gets_suffix()
    {
        var (admin, _, entry) = await SetupAsync();
        await UploadAsync(admin, entry.Id, "a.png", Png);

        await UploadAsync(admin, entry.Id, "a.png", Png);

        Assert.Equal([$"{entry.Id}-a (2).png", $"{entry.Id}-a.png"], (await ReloadAsync(admin, entry)).Images.Order());
    }

    [Fact]
    public async Task Deleting_entry_removes_its_images_but_stale_version_keeps_them()
    {
        var (admin, _, entry) = await SetupAsync();
        await UploadAsync(admin, entry.Id, "a.png", Png);

        var stale = await admin.DeleteAsync($"/api/status-entries/{entry.Id}?version=99", Ct);
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        Assert.Single(FilesOnDisk());
        var deleted = await admin.DeleteAsync($"/api/status-entries/{entry.Id}?version={entry.Version}", Ct);

        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        Assert.Empty(FilesOnDisk());
        Assert.Equal(0, await Fixture.QueryOneAsync<long>("SELECT COUNT(*) FROM job_status_images"));
    }

    [Fact]
    public async Task Employee_cannot_change_others_images_but_can_download()
    {
        var employee = await Fixture.LoginAsEmployeeAsync();
        var (admin, _, entry) = await SetupAsync();
        var name = (await (await UploadAsync(admin, entry.Id, "a.png", Png)).Content.ReadFromJsonAsync<FileDto>(Ct))!.Name;

        var upload = await UploadAsync(employee, entry.Id, "b.png", Png);
        var delete = await employee.DeleteAsync($"/api/status-entries/{entry.Id}/images/{Uri.EscapeDataString(name)}", Ct);
        var download = await employee.GetAsync($"/api/status-entries/{entry.Id}/images/{Uri.EscapeDataString(name)}", Ct);

        Assert.Equal(HttpStatusCode.Forbidden, upload.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, delete.StatusCode);
        Assert.Equal(HttpStatusCode.OK, download.StatusCode);
    }

    [Fact]
    public async Task Unknown_entry_or_image_is_404()
    {
        var (admin, _, entry) = await SetupAsync();

        Assert.Equal(HttpStatusCode.NotFound, (await UploadAsync(admin, 999999, "a.png", Png)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"/api/status-entries/{entry.Id}/images/nope.png", Ct)).StatusCode);
    }

    [Fact]
    public async Task File_server_down_gives_502_and_keeps_entry_and_images()
    {
        var (admin, _, entry) = await SetupAsync();
        await UploadAsync(admin, entry.Id, "a.png", Png);
        var name = $"{entry.Id}-a.png";
        var down = await Fixture.LoginAsync(ApiFixture.AdminUsername, ApiFixture.AdminPassword, services =>
            services.Replace(ServiceDescriptor.Singleton<IFileStore>(new FailingFileStore())));

        Assert.Equal(HttpStatusCode.BadGateway, (await UploadAsync(down, entry.Id, "b.png", Png)).StatusCode);
        Assert.Equal(HttpStatusCode.BadGateway, (await down.GetAsync($"/api/status-entries/{entry.Id}/images/{name}", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadGateway, (await down.DeleteAsync($"/api/status-entries/{entry.Id}/images/{name}", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadGateway, (await down.DeleteAsync($"/api/status-entries/{entry.Id}?version={entry.Version}", Ct)).StatusCode);

        Assert.Equal([name], (await ReloadAsync(admin, entry)).Images);
    }

    [Fact]
    public async Task Entry_changed_during_delete_never_loses_images_without_deleting_the_entry()
    {
        var (admin, _, entry) = await SetupAsync();
        await UploadAsync(admin, entry.Id, "a.png", Png);
        var real = Fixture.Services.GetRequiredService<IFileStore>();
        var racing = await Fixture.LoginAsync(ApiFixture.AdminUsername, ApiFixture.AdminPassword, services =>
            services.Replace(ServiceDescriptor.Singleton<IFileStore>(new VersionBumpingStore(real, Fixture, entry.Id))));

        var response = await racing.DeleteAsync($"/api/status-entries/{entry.Id}?version={entry.Version}", Ct);

        var entryExists = await Fixture.QueryOneAsync<long>($"SELECT COUNT(*) FROM job_status_entries WHERE id = {entry.Id}") == 1;
        if (response.StatusCode == HttpStatusCode.Conflict) Assert.Single(FilesOnDisk());
        else Assert.False(entryExists);
    }

    private sealed class VersionBumpingStore(IFileStore inner, ApiFixture fixture, int entryId) : IFileStore
    {
        public Task<bool> PingAsync() => inner.PingAsync();

        public Task<IReadOnlyList<StoredItem>> ListAsync(string folder) => inner.ListAsync(folder);

        public Task EnsureFolderAsync(string folder) => inner.EnsureFolderAsync(folder);

        public Task WriteAsync(string path, Stream content) => inner.WriteAsync(path, content);

        public Task<bool> TryCreateAsync(string path, Stream content) => inner.TryCreateAsync(path, content);

        public Task<Stream?> OpenReadAsync(string path) => inner.OpenReadAsync(path);

        public async Task<bool> DeleteAsync(string path)
        {
            await fixture.ExecuteAsync($"UPDATE job_status_entries SET version = version + 1 WHERE id = {entryId}");
            return await inner.DeleteAsync(path);
        }
    }

    [Fact]
    public async Task Parallel_uploads_never_exceed_ten_images()
    {
        var (admin, _, entry) = await SetupAsync();

        var responses = await Task.WhenAll(Enumerable.Range(0, 14).Select(i => UploadAsync(admin, entry.Id, $"bild{i}.png", Png)));

        Assert.Equal(10, responses.Count(r => r.StatusCode == HttpStatusCode.Created));
        Assert.Equal(4, responses.Count(r => r.StatusCode == HttpStatusCode.BadRequest));
        Assert.Equal(10, (await ReloadAsync(admin, entry)).Images.Count);
        Assert.Equal(10, FilesOnDisk().Length);
    }

    [Fact]
    public async Task Failed_file_write_leaves_no_image_row()
    {
        var (admin, _, entry) = await SetupAsync();
        var failing = await Fixture.LoginAsync(ApiFixture.AdminUsername, ApiFixture.AdminPassword, services =>
            services.Replace(ServiceDescriptor.Singleton<IFileStore>(new CreateFailingStore(new LocalFileStore(Fixture.FilesRoot)))));

        var response = await UploadAsync(failing, entry.Id, "a.png", Png);

        Assert.Equal(HttpStatusCode.BadGateway, response.StatusCode);
        Assert.Empty((await ReloadAsync(admin, entry)).Images);
    }

    [Fact]
    public async Task Upload_after_the_file_vanished_from_the_store_gets_a_new_name()
    {
        var (admin, _, entry) = await SetupAsync();
        await Fixture.ExecuteAsync($"INSERT INTO job_status_images (entry_id, file_name) VALUES ({entry.Id}, '{entry.Id}-a.png')");

        var response = await UploadAsync(admin, entry.Id, "a.png", Png);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal($"{entry.Id}-a (2).png", (await response.Content.ReadFromJsonAsync<FileDto>(Ct))!.Name);
    }

    [Fact]
    public async Task Names_differing_only_by_accent_are_both_stored()
    {
        var (admin, _, entry) = await SetupAsync();

        var first = await UploadAsync(admin, entry.Id, "cafe.png", Png);
        var second = await UploadAsync(admin, entry.Id, "café.png", Png);

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.Created, second.StatusCode);
    }

    private sealed class CreateFailingStore(IFileStore inner) : IFileStore
    {
        public Task<bool> PingAsync() => inner.PingAsync();

        public Task<IReadOnlyList<StoredItem>> ListAsync(string folder) => inner.ListAsync(folder);

        public Task EnsureFolderAsync(string folder) => inner.EnsureFolderAsync(folder);

        public Task WriteAsync(string path, Stream content) => inner.WriteAsync(path, content);

        public Task<bool> TryCreateAsync(string path, Stream content) => throw new FileStoreException("down");

        public Task<Stream?> OpenReadAsync(string path) => inner.OpenReadAsync(path);

        public Task<bool> DeleteAsync(string path) => inner.DeleteAsync(path);
    }
}
