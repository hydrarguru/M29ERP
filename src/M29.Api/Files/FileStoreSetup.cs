namespace M29.Api.Files;

public static class FileStoreSetup
{
    public static IServiceCollection AddM29Files(this IServiceCollection services, IConfiguration configuration)
    {
        var root = configuration["Files:Root"];
        if (string.IsNullOrWhiteSpace(root)) throw new InvalidOperationException("Set Nextcloud:Url or Files:Root.");
        return services.AddSingleton<IFileStore>(new LocalFileStore(root));
    }
}
