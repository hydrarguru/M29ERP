using System.Net;
using System.Net.Http.Json;
using Dapper;
using M29.Contracts;
using M29.Api.Files;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using static M29.Api.Tests.FileTests;

namespace M29.Api.Tests;

public class FileHardeningTests(ApiFixture fixture) : ApiTest(fixture)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Delete_of_a_subfolder_name_returns_404_and_keeps_the_images()
    {
        var admin = await Fixture.LoginAsync(ApiFixture.AdminUsername, ApiFixture.AdminPassword, services =>
            services.Replace(ServiceDescriptor.Singleton<IFileStore>(new FolderDeletingStore(new LocalFileStore(Fixture.FilesRoot), Fixture.FilesRoot))));
        var job = await CreateJobAsync(admin);
        var entry = await StatusEntryTests.AddAsync(admin, job.Id);
        var part = new ByteArrayContent([0x89, 0x50, 0x4E, 0x47, 1]);
        var upload = await admin.PostAsync($"/api/status-entries/{entry.Id}/images", new MultipartFormDataContent { { part, "file", "a.png" } }, Ct);
        Assert.Equal(HttpStatusCode.Created, upload.StatusCode);

        var response = await admin.DeleteAsync($"/api/jobs/{job.Id}/files/{FileFolder.Reports}/Bilder", Ct);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        var images = Directory.EnumerateFiles(Fixture.FilesRoot, "*.png", SearchOption.AllDirectories);
        Assert.Single(images);
    }

    [Fact]
    public async Task Mail_names_differing_only_by_accent_keep_their_own_metadata()
    {
        var admin = await Fixture.LoginAsAdminAsync();
        var job = await CreateJobAsync(admin);
        var first = SampleMail.Eml("From: a@b.test\r\nSubject: Första\r\nDate: Tue, 10 Nov 2026 09:30:00 +0000");
        var second = SampleMail.Eml("From: a@b.test\r\nSubject: Andra\r\nDate: Tue, 10 Nov 2026 09:30:00 +0000");

        await UploadAsync(admin, job.Id, FileFolder.Mail, "cafe.eml", first);
        await UploadAsync(admin, job.Id, FileFolder.Mail, "café.eml", second);

        var rows = await Fixture.QueryAsync<string>("SELECT subject FROM job_mails ORDER BY id");
        Assert.Equal(["Första", "Andra"], rows);
    }

    [Fact]
    public async Task Listing_mails_survives_a_stale_row_that_differs_only_by_case()
    {
        var admin = await Fixture.LoginAsAdminAsync();
        var job = await CreateJobAsync(admin);
        await Fixture.ExecuteAsync($"INSERT INTO job_mails (job_id, file_name, subject, sender) VALUES ({job.Id}, 'Test.eml', 'Gammal', 'a')");
        await UploadAsync(admin, job.Id, FileFolder.Mail, "test.eml", SampleMail.Offer);

        var response = await admin.GetAsync($"/api/jobs/{job.Id}/files/{FileFolder.Mail}", Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private sealed class FolderDeletingStore(IFileStore inner, string root) : IFileStore
    {
        public Task<bool> PingAsync() => inner.PingAsync();

        public Task<IReadOnlyList<StoredItem>> ListAsync(string folder) => inner.ListAsync(folder);

        public Task EnsureFolderAsync(string folder) => inner.EnsureFolderAsync(folder);

        public Task WriteAsync(string path, Stream content) => inner.WriteAsync(path, content);

        public Task<bool> TryCreateAsync(string path, Stream content) => inner.TryCreateAsync(path, content);

        public Task<Stream?> OpenReadAsync(string path) => inner.OpenReadAsync(path);

        public Task<bool> DeleteAsync(string path)
        {
            var folder = Path.Combine(root, path);
            if (!Directory.Exists(folder)) return inner.DeleteAsync(path);
            Directory.Delete(folder, true);
            return Task.FromResult(true);
        }
    }
}
