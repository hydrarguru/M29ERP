using M29.Contracts;

namespace M29.Api.Files;

public static class FileRules
{
    public const long MaxBytes = FileFolder.MaxBytes;

    private static readonly string[] ImageTypes = [".png", ".jpg", ".jpeg", ".gif", ".webp"];
    private static readonly string[] MailTypes = [".eml", ".msg"];
    private static readonly string[] BlockedTypes = [".exe", ".dll", ".bat", ".cmd", ".com", ".msi", ".js", ".vbs", ".ps1", ".sh"];

    public static string? Validate(string folderKey, string fileName, long length)
    {
        if (length <= 0) return "The file is empty.";
        if (length > MaxBytes) return "The file is larger than 25 MB.";
        var extension = Path.GetExtension(fileName).ToLowerInvariant();
        return folderKey switch
        {
            FileFolder.Images => ImageTypes.Contains(extension) ? null : "Only png, jpg, jpeg, gif and webp images are allowed.",
            FileFolder.Mail => MailTypes.Contains(extension) ? null : "Only eml and msg files are allowed.",
            FileFolder.SupplierOffers => BlockedTypes.Contains(extension) ? "This file type is not allowed." : null,
            _ => "Files cannot be uploaded to this folder.",
        };
    }

    private const int MaxNameLength = 150;
    private const int MaxExtensionLength = 20;

    public static string SafeName(string fileName)
    {
        var name = fileName[(fileName.LastIndexOfAny(['/', '\\']) + 1)..];
        var extension = Path.GetExtension(name);
        if (extension.Length > MaxExtensionLength) extension = "";
        var stem = FolderNames.Clean(name[..^extension.Length], MaxNameLength - extension.Length);
        return FolderNames.Clean(stem + extension, MaxNameLength);
    }

    public static string Unique(string name, IEnumerable<string> existing)
    {
        var taken = existing.ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (!taken.Contains(name)) return name;
        var extension = Path.GetExtension(name);
        var stem = name[..^extension.Length];
        for (var n = 2; ; n++)
        {
            var candidate = $"{stem} ({n}){extension}";
            if (!taken.Contains(candidate)) return candidate;
        }
    }
}
