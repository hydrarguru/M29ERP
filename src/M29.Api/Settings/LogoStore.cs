using Dapper;
using MySqlConnector;
using QuestPDF.Infrastructure;

namespace M29.Api.Settings;

public static class LogoStore
{
    public const int MaxBytes = M29.Contracts.SettingsDto.MaxLogoBytes;

    public sealed record Logo(string ContentType, byte[] Content);

    public static Task<Logo?> GetAsync(MySqlConnection connection) =>
        connection.QuerySingleOrDefaultAsync<Logo>("SELECT content_type AS ContentType, content FROM company_logo WHERE id = 1");

    public static Task SaveAsync(MySqlConnection connection, Logo logo) =>
        connection.ExecuteAsync(
            "INSERT INTO company_logo (id, content_type, content) VALUES (1, @ContentType, @Content) ON DUPLICATE KEY UPDATE content_type = @ContentType, content = @Content", logo);

    public static Task DeleteAsync(MySqlConnection connection) => connection.ExecuteAsync("DELETE FROM company_logo WHERE id = 1");

    public static string? ContentTypeOf(byte[] content)
    {
        if (content.AsSpan().StartsWith(new byte[] { 0x89, 0x50, 0x4E, 0x47 })) return "image/png";
        if (content.AsSpan().StartsWith(new byte[] { 0xFF, 0xD8, 0xFF })) return "image/jpeg";
        return null;
    }

    public static bool Decodes(byte[] content)
    {
        try
        {
            Image.FromBinaryData(content);
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }
}
