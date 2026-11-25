using System.Text.RegularExpressions;
using M29.Contracts;

namespace M29.Api.Files;

public static partial class FolderNames
{
    public const string Root = "M29 ERP";

    public static string Customer(int number, string name) => $"{number} {Clean(name, 100)}";

    public static string Job(string number, string title) => $"{number} {Clean(title, 100)}";

    public static string Sub(string folderKey) => folderKey switch
    {
        FileFolder.Images => "Bilder",
        FileFolder.Mail => "Mejl",
        FileFolder.SupplierOffers => "Leverantörsofferter",
        FileFolder.Offers => "Offerter",
        FileFolder.Reports => "Rapporter",
        _ => throw new ArgumentException($"Unknown folder '{folderKey}'.", nameof(folderKey)),
    };

    public static string Prefix(string numberPart) => numberPart + " ";

    public static string Clean(string name, int maxLength)
    {
        var cleaned = Whitespace().Replace(Forbidden().Replace(name, "-"), " ").Trim(' ', '.');
        if (cleaned.Length > maxLength) cleaned = cleaned[..maxLength].Trim(' ', '.');
        return cleaned.Length == 0 ? "-" : cleaned;
    }

    [GeneratedRegex(@"[\\/:*?""<>|\p{Cc}]")]
    private static partial Regex Forbidden();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();
}
