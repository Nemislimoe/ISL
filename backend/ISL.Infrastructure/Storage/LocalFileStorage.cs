using ISL.Application.Abstractions;

namespace ISL.Infrastructure.Storage;

public class LocalFileStorage : IFileStorage
{
    private const string UrlPrefix = "/uploads";

    private readonly string _rootPath;

    public LocalFileStorage(string rootPath)
    {
        _rootPath = Path.GetFullPath(rootPath);
    }

    public async Task<string> SaveAsync(string folder, string extension, Stream content, CancellationToken ct = default)
    {
        var fileName = $"{Guid.NewGuid():N}{extension}";
        var directory = Path.Combine(_rootPath, folder);
        Directory.CreateDirectory(directory);

        var fullPath = Path.Combine(directory, fileName);
        await using var file = new FileStream(fullPath, FileMode.CreateNew, FileAccess.Write);
        await content.CopyToAsync(file, ct);

        return $"{UrlPrefix}/{folder}/{fileName}";
    }

    public Task DeleteAsync(string url, CancellationToken ct = default)
    {
        if (!url.StartsWith(UrlPrefix + "/", StringComparison.Ordinal))
            return Task.CompletedTask;

        var relative = url[(UrlPrefix.Length + 1)..].Replace('/', Path.DirectorySeparatorChar);
        var fullPath = Path.GetFullPath(Path.Combine(_rootPath, relative));

        // захист від виходу за межі кореневої теки (../)
        if (!fullPath.StartsWith(_rootPath + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            return Task.CompletedTask;

        if (File.Exists(fullPath))
            File.Delete(fullPath);

        return Task.CompletedTask;
    }
}