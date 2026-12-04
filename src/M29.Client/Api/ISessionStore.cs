namespace M29.Client.Api;

public interface ISessionStore
{
    string? Load();

    void Save(string value);

    void Clear();
}
