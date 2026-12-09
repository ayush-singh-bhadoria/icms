using ICMS.Core.Entities;
using ICMS.Core.Models;

namespace ICMS.Core.Services;

public static class ClaimBusinessValidator
{
    public static ClaimValidationResult ValidateForSubmission(
        Claim claim,
        Policy? policy,
        int claimantUserId,
        bool duplicateReferenceExists)
    {
        var errors = new List<string>();

        if (policy is null)
        {
            errors.Add("Selected policy record was not found.");
            return ClaimValidationResult.Invalid(errors.ToArray());
        }

        if (!policy.IsActive)
        {
            errors.Add($"Policy {policy.PolicyNumber} is inactive.");
        }

        if (policy.UserId != claimantUserId)
        {
            errors.Add($"Policy {policy.PolicyNumber} does not belong to the claimant.");
        }

        var incidentDate = claim.IncidentDate.Date;
        if (incidentDate < policy.StartDate.Date || incidentDate > policy.EndDate.Date)
        {
            errors.Add(
                $"Incident date ({incidentDate:yyyy-MM-dd}) falls outside policy coverage period ({policy.StartDate:yyyy-MM-dd} to {policy.EndDate:yyyy-MM-dd}).");
        }

        if (claim.ClaimAmount <= 0)
        {
            errors.Add("Claim amount must be greater than zero.");
        }
        else if (claim.ClaimAmount > policy.RemainingLimit)
        {
            errors.Add(
                $"Claim amount ({claim.ClaimAmount:N2}) exceeds remaining coverage limit ({policy.RemainingLimit:N2}) on policy {policy.PolicyNumber}.");
        }

        if (string.IsNullOrWhiteSpace(claim.ClaimReference))
        {
            errors.Add("A unique claim reference is required.");
        }
        else if (duplicateReferenceExists)
        {
            errors.Add($"Claim reference '{claim.ClaimReference}' already exists for policy {policy.PolicyNumber}.");
        }

        if (string.IsNullOrWhiteSpace(claim.SupportingDocumentName) ||
            string.IsNullOrWhiteSpace(claim.SupportingDocumentBlobPath))
        {
            errors.Add("A supporting receipt or evidence document is required.");
        }

        return errors.Count == 0
            ? ClaimValidationResult.Eligible()
            : ClaimValidationResult.Invalid(errors.ToArray());
    }
}
