namespace M29.Api.Files;

public static class FileStoreSetup
{
    public static IServiceCollection AddM29Files(this IServiceCollection services, IConfiguration configuration)
    {
        var url = configuration["Nextcloud:Url"];
        if (!string.IsNullOrWhiteSpace(url))
        {
            var user = configuration["Nextcloud:User"];
            var password = configuration["Nextcloud:AppPassword"];
            if (string.IsNullOrWhiteSpace(user) || string.IsNullOrWhiteSpace(password))
            {
                throw new InvalidOperationException("Nextcloud:User and Nextcloud:AppPassword are required when Nextcloud:Url is set.");
            }

            return services.AddSingleton<IFileStore>(new NextcloudFileStore(new HttpClient(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(5) }), url, user, password));
        }

        var root = configuration["Files:Root"];
        if (string.IsNullOrWhiteSpace(root)) throw new InvalidOperationException("Set Nextcloud:Url or Files:Root.");
        return services.AddSingleton<IFileStore>(new LocalFileStore(root));
    }
}
