using MimeKit;

namespace M29.Api.Files;

public record MailInfo(string Subject, string Sender, DateTime? SentAtUtc);

public static class MailMetadata
{
    private const int MaxLength = 500;
    private const string NoSubject = "(ingen rubrik)";
    private const string NoSender = "(okänd avsändare)";

    public static MailInfo Read(string fileName, Stream content)
    {
        try
        {
            var info = Path.GetExtension(fileName).Equals(".msg", StringComparison.OrdinalIgnoreCase) ? ReadMsg(content) : ReadEml(content);
            return info with { Subject = Shorten(info.Subject, NoSubject), Sender = Shorten(info.Sender, NoSender) };
        }
        catch (Exception e) when (e is not InvalidDataException)
        {
            throw new InvalidDataException("The file is not a readable mail message.", e);
        }
    }

    private static MailInfo ReadEml(Stream content)
    {
        var message = MimeMessage.Load(content);
        var from = message.From.Mailboxes.FirstOrDefault();
        if (from is null && string.IsNullOrWhiteSpace(message.Subject) && message.Date == DateTimeOffset.MinValue)
        {
            throw new InvalidDataException("The file has no mail headers.");
        }

        var sender = from is null ? "" : string.IsNullOrWhiteSpace(from.Name) ? from.Address : $"{from.Name} <{from.Address}>";
        return new MailInfo(message.Subject ?? "", sender, message.Date == DateTimeOffset.MinValue ? null : message.Date.UtcDateTime);
    }

    private static MailInfo ReadMsg(Stream content)
    {
        using var message = new MsgReader.Outlook.Storage.Message(content, FileAccess.Read);
        var sender = message.Sender;
        var email = sender?.Email;
        var name = sender?.DisplayName;
        var display = string.IsNullOrWhiteSpace(email) ? name ?? "" : string.IsNullOrWhiteSpace(name) || name == email ? email : $"{name} <{email}>";
        return new MailInfo(message.Subject ?? "", display, message.SentOn?.UtcDateTime);
    }

    private static string Shorten(string value, string fallback)
    {
        var trimmed = value.Trim();
        if (trimmed.Length == 0) return fallback;
        return trimmed.Length > MaxLength ? trimmed[..MaxLength] : trimmed;
    }
}
