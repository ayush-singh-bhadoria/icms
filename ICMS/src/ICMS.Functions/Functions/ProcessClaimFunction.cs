using System.Text.Json;
using Azure.Storage.Blobs;
using ICMS.Core.Models;
using ICMS.Core.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace ICMS.Functions.Functions;

public class ProcessClaimFunction
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly ClaimProcessingService _processingService;
    private readonly BlobServiceClient _blobServiceClient;
    private readonly IConfiguration _configuration;
    private readonly ILogger<ProcessClaimFunction> _logger;

    public ProcessClaimFunction(
        ClaimProcessingService processingService,
        BlobServiceClient blobServiceClient,
        IConfiguration configuration,
        ILogger<ProcessClaimFunction> logger)
    {
        _processingService = processingService;
        _blobServiceClient = blobServiceClient;
        _configuration = configuration;
        _logger = logger;
    }

    [Function("ProcessClaim")]
    public async Task<IActionResult> ProcessClaim(
        [HttpTrigger(AuthorizationLevel.Function, "post", Route = "claims/process")] HttpRequest req,
        CancellationToken cancellationToken)
    {
        using var reader = new StreamReader(req.Body);
        var rawBody = await reader.ReadToEndAsync(cancellationToken);

        if (string.IsNullOrWhiteSpace(rawBody))
        {
            return new BadRequestObjectResult(new { error = "Request body cannot be empty." });
        }

        ClaimRequestPayload? payload = null;

        // Check if called by Logic App with Event Grid blob reference { blobUrl, subject }
        using var doc = JsonDocument.Parse(rawBody);
        var root = doc.RootElement;

        if (root.TryGetProperty("subject", out var subjectProp) || root.TryGetProperty("blobUrl", out var urlProp))
        {
            var blobPath = ExtractBlobPath(
                root.TryGetProperty("subject", out var s) ? s.GetString() : null,
                root.TryGetProperty("blobUrl", out var u) ? u.GetString() : null);

            if (string.IsNullOrWhiteSpace(blobPath))
            {
                return new BadRequestObjectResult(new { error = "Could not resolve blob path from Event Grid payload." });
            }

            var containerName = _configuration["ClaimsContainerName"] ?? "icms-claims";
            var container = _blobServiceClient.GetBlobContainerClient(containerName);
            var blobClient = container.GetBlobClient(blobPath);

            if (!await blobClient.ExistsAsync(cancellationToken))
            {
                return new NotFoundObjectResult(new { error = $"Blob '{blobPath}' not found in container '{containerName}'." });
            }

            var download = await blobClient.DownloadContentAsync(cancellationToken);
            payload = JsonSerializer.Deserialize<ClaimRequestPayload>(download.Value.Content.ToString(), JsonOptions);
        }
        else
        {
            payload = JsonSerializer.Deserialize<ClaimRequestPayload>(rawBody, JsonOptions);
        }

        if (payload is null)
        {
            return new BadRequestObjectResult(new { error = "Invalid claim request payload." });
        }

        _logger.LogInformation(
            "Processing ClaimId={ClaimId}, SubmissionId={SubmissionId} via Azure Function.",
            payload.ClaimId,
            payload.SubmissionId);

        var outcome = await _processingService.ProcessSubmittedClaimAsync(payload, cancellationToken);
        return new OkObjectResult(outcome);
    }

    [Function("ApproveClaim")]
    public async Task<IActionResult> ApproveClaim(
        [HttpTrigger(AuthorizationLevel.Function, "post", Route = "claims/approve")] HttpRequest req,
        CancellationToken cancellationToken)
    {
        var dto = await JsonSerializer.DeserializeAsync<ApproveClaimDto>(req.Body, JsonOptions, cancellationToken);
        if (dto is null || dto.ClaimId <= 0)
        {
            return new BadRequestObjectResult(new { error = "Valid claimId and approvedAmount are required." });
        }

        var outcome = await _processingService.ApproveClaimAsync(
            dto.ClaimId,
            dto.ApprovedAmount,
            dto.Reason,
            dto.ActorEmail ?? "azure-function@icms.local",
            cancellationToken);

        return outcome.Succeeded
            ? new OkObjectResult(outcome)
            : new BadRequestObjectResult(outcome);
    }

    private string? ExtractBlobPath(string? subject, string? blobUrl)
    {
        var containerName = _configuration["ClaimsContainerName"] ?? "icms-claims";
        var marker = $"/containers/{containerName}/blobs/";
        if (!string.IsNullOrWhiteSpace(subject))
        {
            var idx = subject.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
            if (idx >= 0)
            {
                return subject[(idx + marker.Length)..];
            }
        }

        if (!string.IsNullOrWhiteSpace(blobUrl) && Uri.TryCreate(blobUrl, UriKind.Absolute, out var uri))
        {
            var path = uri.AbsolutePath.TrimStart('/');
            var prefix = $"{containerName}/";
            return path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
                ? path[prefix.Length..]
                : path;
        }

        return null;
    }

    public sealed class ApproveClaimDto
    {
        public int ClaimId { get; set; }
        public decimal ApprovedAmount { get; set; }
        public string? Reason { get; set; }
        public string? ActorEmail { get; set; }
    }
}
