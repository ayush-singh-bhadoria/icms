# Insurance Claim Management System (ICMS) — High-Level Design (HLD)

## 1. Objective & Scope
Automate submission, validation, review, and tracking of simple insurance reimbursement claims against fictional policy records. Policyholders upload claim details and supporting documents; Claims Administrators manage policy types, policy assignments, claimant accounts, reviewer assignments, claim reviews, approvals/rejections, and reports. Approved amounts and remaining policy coverage limits are tracked transactionally without real financial payments.

---

## 2. System Architecture

```
+-----------------------------+     HTTPS      +------------------------------------------+
| Policyholder / Claims Admin | -------------> | ASP.NET Core MVC (.NET 9.0) Web App       |
+-----------------------------+                | - Razor Views (.cshtml), HTML, CSS, JS   |
                                               | - Cookie Auth & Role Authorization       |
                                               | - C# Services + EF Core 9 (Same Web App) |
                                               +------+----------------------------+------+
                                                      |                            |
                                   Read/Write SQL     |                            | Upload JSON + Evidence
                                                      v                            v
+-----------------------------+                +---------------+          +-------------------------------+
| Azure SQL Database          | <------------- | Azure Function|          | Azure Blob Storage (Private)  |
| (SQL Server 2019 locally)   |   Idempotent   | Persist &     |          | - requests/{submissionId}.json|
+-----------------------------+   TX Recheck   | Validate      |          | - evidence/{submissionId}/... |
       ^                                       +-------+-------+          +---------------+---------------+
       |                                               ^                                  |
       |                                               | Invoke                           | BlobCreated
       |                                               | (Decision/Persist)               v (requests/ prefix)
       |                                       +-------+----------------------------------+---------------+
       +---------------------------------------| Azure Logic App                                          |
           Notification Log / Email            | 1. Triggered by Event Grid on request JSON creation only |
                                               | 2. Reads Blob JSON & calls Function for validation       |
                                               | 3. Routes valid -> PendingReview / invalid -> Rejected   |
                                               | 4. Sends notification email / test inbox entry           |
                                               +----------------------------------------------------------+
```

---

## 3. Roles & Responsibilities
- **ClaimsAdmin**
  - Add, update, and delete **Policy Types** and **Policy Records**.
  - Maintain **Claimant accounts**, **policy assignments**, and **assigned reviewer metadata** (no separate 3rd login role; review and final decision are managed by Claims Admin).
  - View pending claims, assign reviewer names/notes, request corrected supporting documents, or **Approve / Reject** claims with reasons and approved amounts.
  - View and filter **Claim Reports** by status, policy type, and date range.
- **Policyholder**
  - View own active policies and **remaining claim limit**.
  - Add, update, and delete own **Draft** claims (incident date, amount, unique reference, description).
  - Upload supporting evidence and **submit claims**.
  - Track claim processing status, respond to **Requests for Corrected Documents** (upload updated document + response note), and view claim history & approved amounts.

---

## 4. Relational Data Model (EF Core 9 Code First)

| Table | Key Columns | Purpose |
|---|---|---|
| `Users` | `Id`, `Email` (unique), `FullName`, `PasswordHash`, `Role`, `IsActive`, `CreatedAtUtc` | Stores Policyholder and ClaimsAdmin accounts |
| `PolicyTypes` | `Id`, `Code` (unique), `Name`, `Description`, `DefaultCoverageLimit`, `IsActive` | Master catalog of insurance policy types |
| `Policies` | `Id`, `PolicyNumber` (unique), `PolicyTypeId` (FK), `UserId` (FK), `TotalLimit`, `RemainingLimit`, `StartDate`, `EndDate`, `IsActive`, `RowVersion` | Assigned policy records with optimistic concurrency token |
| `Claims` | `Id`, `PolicyId` (FK), `UserId` (FK), `ClaimReference` (unique per `PolicyId`), `IncidentDate`, `ClaimAmount`, `ApprovedAmount`, `Description`, `SupportingDocumentName`, `SupportingDocumentBlobPath`, `RequestJsonBlobPath`, `SubmissionId`, `Status`, `ProcessingStatus`, `AssignedReviewer`, `DecisionReason`, `CorrectionRequestNote`, `PolicyholderResponseNote`, `SubmittedAtUtc`, `ReviewedAtUtc`, `RowVersion` | Full claim lifecycle & Azure processing tracking |
| `ClaimAuditLogs` | `Id`, `ClaimId` (FK), `SubmissionId`, `Action`, `ActorEmail`, `Notes`, `CreatedAtUtc` | Idempotency tracking & full audit trail |
| `NotificationLogs` | `Id`, `ClaimId` (FK), `RecipientEmail`, `Subject`, `Message`, `Channel`, `SentAtUtc` | Notification log for Logic App / local inbox verification |

---

## 5. Business Validation & Concurrency Rules
1. **Policy Ownership & Active Coverage:** Policy must be active, belong to the submitting claimant, and satisfy `Policy.StartDate <= Claim.IncidentDate <= Policy.EndDate`.
2. **Positive Amount & Coverage Limit:** `ClaimAmount > 0` and `ClaimAmount <= Policy.RemainingLimit`.
3. **Supporting Document & Unique Reference:** A supporting document is mandatory on submission, and `(PolicyId, ClaimReference)` must be unique.
4. **Atomic Approval & Concurrency Recheck:** Approval runs inside an explicit SQL transaction (`IsolationLevel.Serializable` / EF Core `RowVersion` concurrency check) verifying `ApprovedAmount <= Policy.RemainingLimit` before deducting `Policy.RemainingLimit -= ApprovedAmount`.
5. **Idempotency:** Azure Function checks `Claim.SubmissionId` and `ClaimAuditLogs` before processing so duplicate Event Grid deliveries never double-process or double-deduct coverage.

---

## 6. Security & Exception Handling
- **Authentication:** ASP.NET Core Cookie Authentication (`HttpOnly`, `SameSite=Lax`, `Secure` in HTTPS) with PBKDF2 password hashing (`PasswordHasher<AppUser>`).
- **Authorization:** `[Authorize(Roles = ...)]` on controllers plus explicit record ownership checks (`claim.UserId == currentUserId`).
- **CSRF & Validation:** `[ValidateAntiForgeryToken]` on all state-changing POST forms; Data Annotations + client-side unobtrusive validation + server-side domain rules.
- **Exception Handling:** `GlobalExceptionMiddleware` catches unhandled exceptions, logs correlation IDs, and routes users to `/Home/Error` (Common Error page) without exposing stack traces.
- **Storage Security:** Azure Blob Storage containers are strictly private (`PublicAccessType.None`). Credentials are supplied via Managed Identity (`DefaultAzureCredential`) or secure App Settings—never committed to source control.
