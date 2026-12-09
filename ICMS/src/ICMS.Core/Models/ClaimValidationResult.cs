namespace ICMS.Core.Models;

public sealed class ClaimValidationResult
{
    public bool IsEligible { get; init; }
    public string Reason { get; init; } = string.Empty;
    public IReadOnlyList<string> Errors { get; init; } = Array.Empty<string>();

    public static ClaimValidationResult Eligible(string reason = "Claim satisfies all policy and coverage rules.")
        => new() { IsEligible = true, Reason = reason };

    public static ClaimValidationResult Invalid(params string[] errors)
        => new()
        {
            IsEligible = false,
            Errors = errors,
            Reason = string.Join(" ", errors)
        };
}

public sealed class ClaimProcessingOutcome
{
    public int ClaimId { get; init; }
    public string SubmissionId { get; init; } = string.Empty;
    public bool IsEligible { get; init; }
    public bool AlreadyProcessed { get; init; }
    public string Status { get; init; } = string.Empty;
    public string Message { get; init; } = string.Empty;
    public string Reason { get; init; } = string.Empty;
}

public sealed class ClaimDecisionOutcome
{
    public bool Succeeded { get; init; }
    public string Message { get; init; } = string.Empty;

    public static ClaimDecisionOutcome Ok(string message) => new() { Succeeded = true, Message = message };
    public static ClaimDecisionOutcome Fail(string message) => new() { Succeeded = false, Message = message };
}
