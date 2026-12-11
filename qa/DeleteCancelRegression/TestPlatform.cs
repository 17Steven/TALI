namespace Tali.Mobile.Services;

// Isolated desktop substitutes for MAUI storage and authentication.
public static class FileSystem
{
    public static string AppDataDirectory { get; set; } = "";
    public static string CacheDirectory => AppDataDirectory;
    public static string PackageDirectory { get; set; } = "";
    public static Task<Stream> OpenAppPackageFileAsync(string name)
        => Task.FromResult<Stream>(File.OpenRead(Path.Combine(PackageDirectory, name)));
}

public interface ISupabaseAuthSessionService
{
    string AccessRole => "admin";
    Task<string> GetValidAccessTokenAsync(Tali.Mobile.Models.TaliConfig config, CancellationToken cancellationToken = default);
}

public sealed class FakeAuth : ISupabaseAuthSessionService
{
    public Task<string> GetValidAccessTokenAsync(Tali.Mobile.Models.TaliConfig config, CancellationToken cancellationToken = default)
        => Task.FromResult("offline-test-token");
}
