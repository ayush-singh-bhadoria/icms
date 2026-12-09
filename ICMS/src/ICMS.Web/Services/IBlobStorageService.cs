namespace ICMS.Web.Services;

public interface IBlobStorageService
{
    Task<string> UploadBytesAsync(
        string blobPath,
        Stream content,
        string contentType,
        CancellationToken cancellationToken = default);

    Task<string> UploadJsonAsync(
        string blobPath,
        string jsonContent,
        CancellationToken cancellationToken = default);

    Task<(Stream Content, string ContentType)?> DownloadAsync(
        string blobPath,
        CancellationToken cancellationToken = default);
}
