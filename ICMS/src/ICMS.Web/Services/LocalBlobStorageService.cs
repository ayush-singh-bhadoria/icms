using System.Text;

namespace ICMS.Web.Services;

/// <summary>
/// Local disk simulator for Azure Blob Storage when running without Azure Storage / Azurite.
/// </summary>
public sealed class LocalBlobStorageService : IBlobStorageService
{
    private readonly string _rootPath;

    public LocalBlobStorageService(IWebHostEnvironment env)
    {
        _rootPath = Path.Combine(env.ContentRootPath, "App_Data", "local-blobs");
        Directory.CreateDirectory(_rootPath);
    }

    public async Task<string> UploadBytesAsync(
        string blobPath,
        Stream content,
        string contentType,
        CancellationToken cancellationToken = default)
    {
        var fullPath = ResolveSafePath(blobPath);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);

        if (content.CanSeek)
        {
            content.Position = 0;
        }

        await using var fs = new FileStream(fullPath, FileMode.Create, FileAccess.Write, FileShare.None);
        await content.CopyToAsync(fs, cancellationToken);
        return blobPath;
    }

    public async Task<string> UploadJsonAsync(
        string blobPath,
        string jsonContent,
        CancellationToken cancellationToken = default)
    {
        await using var stream = new MemoryStream(Encoding.UTF8.GetBytes(jsonContent));
        return await UploadBytesAsync(blobPath, stream, "application/json", cancellationToken);
    }

    public Task<(Stream Content, string ContentType)?> DownloadAsync(
        string blobPath,
        CancellationToken cancellationToken = default)
    {
        var fullPath = ResolveSafePath(blobPath);
        if (!File.Exists(fullPath))
        {
            return Task.FromResult<(Stream Content, string ContentType)?>(null);
        }

        var ext = Path.GetExtension(fullPath).ToLowerInvariant();
        var contentType = ext switch
        {
            ".pdf" => "application/pdf",
            ".png" => "image/png",
            ".jpg" or ".jpeg" => "image/jpeg",
            ".json" => "application/json",
            _ => "application/octet-stream"
        };

        Stream stream = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read);
        return Task.FromResult<(Stream Content, string ContentType)?>((stream, contentType));
    }

    private string ResolveSafePath(string blobPath)
    {
        var sanitized = blobPath.Replace('\\', '/').TrimStart('/');
        var combined = Path.GetFullPath(Path.Combine(_rootPath, sanitized));
        if (!combined.StartsWith(Path.GetFullPath(_rootPath), StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Invalid blob path.");
        }

        return combined;
    }
}
