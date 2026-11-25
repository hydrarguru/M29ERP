using System.Net;
using System.Net.Http.Json;
using Dapper;
using M29.Api.Files;
using M29.Contracts;
using Microsoft.Extensions.DependencyInjection;

namespace M29.Api.Tests;

public class MailMetadataTests
{
    [Fact]
    public void Reads_eml()
    {
        var info = MailMetadata.Read("a.eml", new MemoryStream(SampleMail.Offer));
        Assert.Equal(("Offert på fönster", "Pelle Leverantör <pelle@lev.test>", new DateTime(2026, 11, 10, 8, 30, 0, DateTimeKind.Utc)), (info.Subject, info.Sender, info.SentAtUtc));
        Assert.Equal(DateTimeKind.Utc, info.SentAtUtc!.Value.Kind);
    }

    [Fact]
    public void Decodes_encoded_subject() =>
        Assert.Equal("Fråga om fönster", MailMetadata.Read("a.eml", new MemoryStream(SampleMail.Eml("From: a@b.test\r\nSubject: =?UTF-8?B?RnLDpWdhIG9tIGbDtm5zdGVy?=\r\nDate: Tue, 10 Nov 2026 09:30:00 +0000"))).Subject);

    [Fact]
    public void Empty_subject_gets_placeholder() =>
        Assert.Equal("(ingen rubrik)", MailMetadata.Read("a.eml", new MemoryStream(SampleMail.Eml("From: a@b.test"))).Subject);

    [Fact]
    public void Reads_msg()
    {
        var bytes = SampleMail.Msg("Offert på fönster", "Pelle Leverantör", "pelle@lev.test", new DateTime(2026, 11, 10, 8, 30, 0, DateTimeKind.Utc));
        var info = MailMetadata.Read("a.msg", new MemoryStream(bytes));
        Assert.Equal(("Offert på fönster", "Pelle Leverantör <pelle@lev.test>", new DateTime(2026, 11, 10, 8, 30, 0, DateTimeKind.Utc)), (info.Subject, info.Sender, info.SentAtUtc));
    }

    [Theory]
    [InlineData("a.eml")]
    [InlineData("a.msg")]
    public void Garbage_is_rejected(string name) =>
        Assert.Throws<InvalidDataException>(() => MailMetadata.Read(name, new MemoryStream("det här är ingen mejlfil"u8.ToArray())));
}

public class MailImportTests(ApiFixture fixture) : ApiTest(fixture)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<List<FileDto>> ListAsync(HttpClient client, int jobId) =>
        (await client.GetFromJsonAsync<List<FileDto>>($"/api/jobs/{jobId}/files/mail", Ct))!;

    [Fact]
    public async Task Eml_upload_stores_file_and_metadata()
    {
        var client = await Fixture.LoginAsEmployeeAsync();
        var job = await FileTests.CreateJobAsync(client);

        var response = await FileTests.UploadAsync(client, job.Id, "mail", "offert.eml", SampleMail.Offer);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var created = (await response.Content.ReadFromJsonAsync<FileDto>(Ct))!;
        Assert.Equal(("Offert på fönster", "Pelle Leverantör <pelle@lev.test>"), (created.Subject, created.Sender));
        var listed = Assert.Single(await ListAsync(client, job.Id));
        Assert.Equal(("offert.eml", "Offert på fönster", new DateTime(2026, 11, 10, 8, 30, 0, DateTimeKind.Utc)), (listed.Name, listed.Subject, listed.SentAt));
        Assert.Equal(DateTimeKind.Utc, listed.SentAt!.Value.Kind);
    }

    [Fact]
    public async Task Msg_upload_stores_file_and_metadata()
    {
        var client = await Fixture.LoginAsEmployeeAsync();
        var job = await FileTests.CreateJobAsync(client);
        var bytes = SampleMail.Msg("Från Outlook", "Lisa", "lisa@lev.test", new DateTime(2026, 11, 11, 7, 0, 0, DateTimeKind.Utc));

        Assert.Equal(HttpStatusCode.Created, (await FileTests.UploadAsync(client, job.Id, "mail", "outlook.msg", bytes)).StatusCode);
        Assert.Equal("Från Outlook", Assert.Single(await ListAsync(client, job.Id)).Subject);
    }

    [Fact]
    public async Task Garbage_file_returns_400_and_stores_nothing()
    {
        var client = await Fixture.LoginAsEmployeeAsync();
        var job = await FileTests.CreateJobAsync(client);
        var response = await FileTests.UploadAsync(client, job.Id, "mail", "trasig.eml", "inte ett mejl"u8.ToArray());

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(await ListAsync(client, job.Id));
        Assert.Equal(0, await Fixture.QueryOneAsync<long>("SELECT COUNT(*) FROM job_mails"));
    }

    [Fact]
    public async Task File_dropped_in_store_lists_without_metadata()
    {
        var client = await Fixture.LoginAsEmployeeAsync();
        var job = await FileTests.CreateJobAsync(client);
        var store = Fixture.Services.GetRequiredService<IFileStore>();
        await store.WriteAsync($"M29 ERP/1001 Åkesson & Söner/{job.Number} Bygg #5/Mejl/direkt.eml", new MemoryStream([1, 2]));

        var listed = Assert.Single(await ListAsync(client, job.Id));
        Assert.Equal(("direkt.eml", null), (listed.Name, listed.Subject));
    }

    [Fact]
    public async Task Delete_removes_metadata_row()
    {
        var client = await Fixture.LoginAsEmployeeAsync();
        var job = await FileTests.CreateJobAsync(client);
        await FileTests.UploadAsync(client, job.Id, "mail", "offert.eml", SampleMail.Offer);

        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"/api/jobs/{job.Id}/files/mail/offert.eml", Ct)).StatusCode);
        Assert.Equal(0, await Fixture.QueryOneAsync<long>("SELECT COUNT(*) FROM job_mails"));
    }

    [Fact]
    public async Task Duplicate_name_gets_suffix_and_own_row()
    {
        var client = await Fixture.LoginAsEmployeeAsync();
        var job = await FileTests.CreateJobAsync(client);
        await FileTests.UploadAsync(client, job.Id, "mail", "offert.eml", SampleMail.Offer);
        await FileTests.UploadAsync(client, job.Id, "mail", "offert.eml", SampleMail.Eml("From: x@y.test\r\nSubject: Andra"));

        var names = (await ListAsync(client, job.Id)).ToDictionary(f => f.Name, f => f.Subject);
        Assert.Equal("Offert på fönster", names["offert.eml"]);
        Assert.Equal("Andra", names["offert (2).eml"]);
    }
}
