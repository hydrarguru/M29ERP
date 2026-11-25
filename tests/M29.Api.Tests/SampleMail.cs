using System.Text;
using OpenMcdf;

namespace M29.Api.Tests;

internal static class SampleMail
{
    public static byte[] Eml(string headers, string body = "Hej!") => Encoding.UTF8.GetBytes($"{headers}\r\n\r\n{body}\r\n");

    public static readonly byte[] Offer = Eml(
        "From: Pelle Leverantör <pelle@lev.test>\r\nTo: info@m29.test\r\nSubject: Offert på fönster\r\nDate: Tue, 10 Nov 2026 09:30:00 +0100\r\nMIME-Version: 1.0\r\nContent-Type: text/plain; charset=utf-8");

    public static byte[] Msg(string subject, string senderName, string senderEmail, DateTime sentUtc)
    {
        using var output = new MemoryStream();
        using (var root = RootStorage.Create(output, OpenMcdf.Version.V3, StorageModeFlags.LeaveOpen))
        {
            Text(root, "001A", "IPM.Note");
            Text(root, "0037", subject);
            Text(root, "0C1A", senderName);
            Text(root, "0C1E", "SMTP");
            Text(root, "0C1F", senderEmail);
            Text(root, "5D01", senderEmail);
            Text(root, "5D02", senderEmail);
            using (var properties = root.CreateStream("__properties_version1.0"))
            {
                using var buffer = new MemoryStream();
                using var writer = new BinaryWriter(buffer);
                writer.Write(new byte[8]);
                writer.Write(0);
                writer.Write(0);
                writer.Write(0);
                writer.Write(0);
                writer.Write(new byte[8]);
                writer.Write(0x00390040u);
                writer.Write(6u);
                writer.Write(sentUtc.ToFileTimeUtc());
                writer.Flush();
                properties.Write(buffer.ToArray());
            }
        }

        return output.ToArray();
    }

    private static void Text(RootStorage root, string tag, string value)
    {
        using var stream = root.CreateStream($"__substg1.0_{tag}001F");
        stream.Write(Encoding.Unicode.GetBytes(value));
    }
}
