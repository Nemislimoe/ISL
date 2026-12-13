namespace ISL.Application.Abstractions;

public interface IFileStorage
{
    /// <summary>
    /// Зберігає файл у вказаній папці й повертає публічний URL (наприклад, /uploads/avatars/abc.jpg).
    /// </summary>
    Task<string> SaveAsync(string folder, string extension, Stream content, CancellationToken ct = default);

    /// <summary>
    /// Видаляє файл за його публічним URL. Якщо файлу немає, нічого не робить.
    /// </summary>
    Task DeleteAsync(string url, CancellationToken ct = default);
}