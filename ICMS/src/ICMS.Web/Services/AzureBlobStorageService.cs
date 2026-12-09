using System.Text;
using Azure.Identity;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;

namespace ICMS.Web.Services;

public sealed class AzureBlobStorageService : IBlobStorageService
{
    private readonly BlobContainerClient _containerClient;

    public AzureBlobStorageService(IConfiguration configuration)
    {
        var section = configuration.GetSection("AzureStorage");
        var containerName = section["ContainerName"] ?? "icms-claims";
        var connectionString = section["ConnectionString"];
        var blobServiceUri = section["BlobServiceUri"];

        BlobServiceClient serviceClient;
        if (!string.IsNullOrWhiteSpace(connectionString))
        {
            serviceClient = new BlobServiceClient(connectionString);
        }
        else if (!string.IsNullOrWhiteSpace(blobServiceUri))
        {
            serviceClient = new BlobServiceClient(new Uri(blobServiceUri), new DefaultAzureCredential());
        }
        else
        {
            throw new InvalidOperationException(
                "AzureStorage is configured for AzureBlob mode, but neither ConnectionString nor BlobServiceUri is provided.");
        }

        _containerClient = serviceClient.GetBlobContainerClient(containerName);
    }

    public async Task<string> UploadBytesAsync(
        string blobPath,
        Stream content,
        string contentType,
        CancellationToken cancellationToken = default)
    {
        // Keep Blob container strictly private (PublicAccessType.None)
        await _containerClient.CreateIfNotExistsAsync(PublicAccessType.None, cancellationToken: cancellationToken);
        var blobClient = _containerClient.GetBlobClient(blobPath);

        if (content.CanSeek)
        {
            content.Position = 0;
        }

        await blobClient.UploadAsync(
            content,
            new BlobUploadOptions
            {
                HttpHeaders = new BlobHttpHeaders { ContentType = contentType }
            },
            cancellationToken);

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

    public async Task<(Stream Content, string ContentType)?> DownloadAsync(
        string blobPath,
        CancellationToken cancellationToken = default)
    {
        var blobClient = _containerClient.GetBlobClient(blobPath);
        if (!await blobClient.ExistsAsync(cancellationToken))
        {
            return null;
        }

        var response = await blobClient.DownloadStreamingAsync(cancellationToken: cancellationToken);
        var contentType = response.Value.Details.ContentType ?? "application/octet-stream";
        return (response.Value.Content, contentType);
    }
}
