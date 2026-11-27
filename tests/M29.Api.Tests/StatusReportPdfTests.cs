using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using M29.Api.Files;
using M29.Api.FollowUp;
using M29.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using static M29.Api.Tests.TimeEntryTests;

namespace M29.Api.Tests;

public class StatusReportPdfTests(ApiFixture fixture) : ApiTest(fixture)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly JobDto Job = new(1, "1042-2611-01", 1, "Åkerö Bygg AB", "Mässmonter Älvsjö", null, null, null, null, null, 1, 0, 1);
    private static readonly CustomerDto Customer = new(1, 1042, "Åkesson & Söner", "556677-8899", "Örjan Ås", null, null, null);
    private static readonly DateOnly Today = new(2026, 11, 15);

    private static readonly byte[] Png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg==");
    private static readonly byte[] Gif = Convert.FromBase64String("R0lGODlhAQABAIAAAAAAAP///yH5BAEAAAAALAAAAAABAAEAAAIBRAA7");
    private static readonly byte[] Jpg = Convert.FromBase64String("/9j/4AAQSkZJRgABAQEASABIAAD/2wBDAP//////////////////////////////////////////////////////////////////////////////////////wgALCAABAAEBAREA/8QAFBABAAAAAAAAAAAAAAAAAAAAAP/aAAgBAQABPxA=");
    private static readonly byte[] Webp = Convert.FromBase64String("UklGRhoAAABXRUJQVlA4TA0AAAAvAAAAEAcQERGIiP4HAA==");

    private static string Header(byte[] pdf) => Encoding.ASCII.GetString(pdf, 0, Math.Min(4, pdf.Length));

    private static int PageCount(byte[] pdf) => System.Text.RegularExpressions.Regex.Matches(Encoding.Latin1.GetString(pdf), @"/Type\s*/Page\b").Count;

    private static StatusEntryDto Dto(int id, int day, string text = "Text") =>
        new(id, 1, new DateOnly(2026, 11, day), text, 1, "Anna", [], DateTime.UtcNow, 1);

    private static ReportEntry Report(string text = "Väggarna är klara.", params byte[][] images) => new(Today, "Anna Anställd", text, images);

    private static Task<HttpResponseMessage> ReportAsync(HttpClient client, int jobId, params int[] ids) =>
        client.PostAsJsonAsync($"/api/jobs/{jobId}/status-reports/pdf", new StatusReportRequest(ids), Ct);

    private static async Task<HttpResponseMessage> UploadAsync(HttpClient client, int entryId, string fileName, byte[] content)
    {
        var part = new ByteArrayContent(content);
        part.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        var response = await client.PostAsync($"/api/status-entries/{entryId}/images", new MultipartFormDataContent { { part, "file", fileName } }, Ct);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return response;
    }

    private string[] FilesOnDisk() =>
        Directory.EnumerateFiles(Fixture.FilesRoot, "*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(Fixture.FilesRoot, f)).Order().ToArray();

    [Fact]
    public void Choose_returns_selected_entries_oldest_first()
    {
        var all = new[] { Dto(1, 12), Dto(2, 10), Dto(3, 11), Dto(4, 10) };

        var chosen = StatusReportPdf.Choose(all, [1, 3, 4]);

        Assert.Equal([4, 3, 1], chosen!.Select(e => e.Id));
    }

    [Fact]
    public void Choose_rejects_empty_unknown_and_foreign_ids()
    {
        var all = new[] { Dto(1, 12), Dto(2, 10) };

        Assert.Null(StatusReportPdf.Choose(all, []));
        Assert.Null(StatusReportPdf.Choose(all, [1, 99]));
    }

    [Fact]
    public void Choose_ignores_duplicate_ids() =>
        Assert.Equal([1], StatusReportPdf.Choose([Dto(1, 12)], [1, 1])!.Select(e => e.Id));

    [Fact]
    public void Render_returns_pdf_bytes() =>
        Assert.Equal("%PDF", Header(StatusReportPdf.Render(Job, Customer, [Report()], Today)));

    [Fact]
    public void Long_text_with_swedish_characters_spans_pages()
    {
        var longText = string.Concat(Enumerable.Repeat("Åkesson & Söner monterade väggar och tak. ", 600));

        var pdf = StatusReportPdf.Render(Job, Customer, [Report(longText)], Today);

        Assert.Equal("%PDF", Header(pdf));
        Assert.True(PageCount(pdf) > 1, $"pages: {PageCount(pdf)}");
    }

    [Fact]
    public void Test_images_are_decodable_by_the_pdf_library()
    {
        foreach (var bytes in new[] { Png, Gif, Jpg, Webp }) Assert.NotNull(QuestPDF.Infrastructure.Image.FromBinaryData(bytes));
        Assert.ThrowsAny<Exception>(() => QuestPDF.Infrastructure.Image.FromBinaryData([1, 2, 3]));
    }

    [Fact]
    public void All_allowed_image_formats_render()
    {
        var pdf = StatusReportPdf.Render(Job, Customer, [Report("Bilder", Png, Gif, Jpg, Webp)], Today);

        Assert.Equal("%PDF", Header(pdf));
        Assert.True(pdf.Length > StatusReportPdf.Render(Job, Customer, [Report("Bilder")], Today).Length);
    }

    [Fact]
    public void Undecodable_and_missing_images_do_not_crash()
    {
        var pdf = StatusReportPdf.Render(Job, Customer, [Report("Bilder", [1, 2, 3], Png)], Today);
        var missing = StatusReportPdf.Render(Job, Customer, [new ReportEntry(Today, "Anna", "Saknas", [null])], Today);

        Assert.Equal("%PDF", Header(pdf));
        Assert.Equal("%PDF", Header(missing));
    }

    [Fact]
    public async Task Pdf_is_returned_and_saved_in_reports_folder()
    {
        var admin = await Fixture.LoginAsAdminAsync();
        var job = await CreateJobAsync(admin);
        var entry = await StatusEntryTests.AddAsync(admin, job.Id);

        var response = await ReportAsync(admin, job.Id, entry.Id);

        var bytes = await response.Content.ReadAsByteArrayAsync(Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/pdf", response.Content.Headers.ContentType!.MediaType);
        Assert.Equal($"Lägesrapport {job.Number} 2026-11-15.pdf", response.Content.Headers.ContentDisposition!.FileNameStar ?? response.Content.Headers.ContentDisposition.FileName);
        Assert.Equal("%PDF", Header(bytes));
        var saved = Assert.Single(FilesOnDisk());
        Assert.EndsWith($"Rapporter/Lägesrapport {job.Number} 2026-11-15.pdf", saved);
        Assert.Equal(bytes, await File.ReadAllBytesAsync(Path.Combine(Fixture.FilesRoot, saved), Ct));
    }

    [Fact]
    public async Task Second_run_same_day_gets_suffix_and_pdfs_are_listed_in_reports()
    {
        var admin = await Fixture.LoginAsAdminAsync();
        var job = await CreateJobAsync(admin);
        var entry = await StatusEntryTests.AddAsync(admin, job.Id);

        await ReportAsync(admin, job.Id, entry.Id);
        await ReportAsync(admin, job.Id, entry.Id);

        var listed = await admin.GetFromJsonAsync<List<FileDto>>($"/api/jobs/{job.Id}/files/reports", Ct);
        Assert.Equal([$"Lägesrapport {job.Number} 2026-11-15 (2).pdf", $"Lägesrapport {job.Number} 2026-11-15.pdf"], listed!.Select(f => f.Name).Order());
    }

    [Fact]
    public async Task Empty_unknown_or_other_jobs_entry_is_400()
    {
        var admin = await Fixture.LoginAsAdminAsync();
        var job = await CreateJobAsync(admin);
        var other = await CreateJobAsync(admin, "Annat");
        var foreign = await StatusEntryTests.AddAsync(admin, other.Id);

        Assert.Equal(HttpStatusCode.BadRequest, (await ReportAsync(admin, job.Id)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await ReportAsync(admin, job.Id, 999999)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await ReportAsync(admin, job.Id, foreign.Id)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await ReportAsync(admin, 999999, foreign.Id)).StatusCode);
        Assert.Empty(FilesOnDisk());
    }

    [Fact]
    public async Task Entry_with_all_image_kinds_and_a_broken_image_still_gives_pdf()
    {
        var admin = await Fixture.LoginAsAdminAsync();
        var job = await CreateJobAsync(admin);
        var entry = await StatusEntryTests.AddAsync(admin, job.Id);
        foreach (var (name, content) in new[] { ("a.png", Png), ("b.gif", Gif), ("c.jpg", Jpg), ("d.webp", Webp), ("e.png", new byte[] { 1, 2, 3 }) })
        {
            await UploadAsync(admin, entry.Id, name, content);
        }

        var response = await ReportAsync(admin, job.Id, entry.Id);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("%PDF", Header(await response.Content.ReadAsByteArrayAsync(Ct)));
    }

    [Fact]
    public async Task Employee_can_generate()
    {
        var employee = await Fixture.LoginAsEmployeeAsync();
        var admin = await Fixture.LoginAsAdminAsync();
        var job = await CreateJobAsync(admin);
        var entry = await StatusEntryTests.AddAsync(admin, job.Id);

        Assert.Equal(HttpStatusCode.OK, (await ReportAsync(employee, job.Id, entry.Id)).StatusCode);
    }

    [Fact]
    public async Task File_server_down_gives_502()
    {
        var admin = await Fixture.LoginAsAdminAsync();
        var job = await CreateJobAsync(admin);
        var entry = await StatusEntryTests.AddAsync(admin, job.Id);
        var down = await Fixture.LoginAsync(ApiFixture.AdminUsername, ApiFixture.AdminPassword, services =>
            services.Replace(ServiceDescriptor.Singleton<IFileStore>(new FailingFileStore())));

        Assert.Equal(HttpStatusCode.BadGateway, (await ReportAsync(down, job.Id, entry.Id)).StatusCode);
    }

    [Fact]
    public async Task Too_many_image_bytes_for_one_report_is_400_and_nothing_is_saved()
    {
        var admin = await Fixture.LoginAsAdminAsync();
        var job = await CreateJobAsync(admin);
        var entry = await StatusEntryTests.AddAsync(admin, job.Id);
        var big = new byte[24 * 1024 * 1024];
        for (var i = 1; i <= 5; i++) await UploadAsync(admin, entry.Id, $"{i}.png", big);

        var response = await ReportAsync(admin, job.Id, entry.Id);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.DoesNotContain(FilesOnDisk(), f => f.EndsWith(".pdf"));
    }
}
