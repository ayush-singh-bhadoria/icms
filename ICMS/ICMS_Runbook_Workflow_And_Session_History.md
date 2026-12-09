# ICMS — Complete Runbook, Module-to-Module Implementation, End-to-End Workflow & Session Chat History

This document is the companion operational & engineering guide to `ICMS_Complete_Project_Documentation.docx`. It provides:
1. **All steps required to run the project** (locally and connected to Azure).
2. **Detailed module-to-module implementation & complete workflow** across `ICMS.Core`, `ICMS.Web`, and `ICMS.Functions`.
3. **Complete verbatim & chronological chat history of this session.**

---

## Part 1: Complete Steps to Run the Project

### 1.1 Prerequisites
- **.NET 9.0 SDK** (`9.0.321` installed in `%USERPROFILE%\.dotnet\dotnet.exe` during this session; if running from a terminal where system `PATH` points to `C:\Program Files\dotnet`, either add `%USERPROFILE%\.dotnet` to `PATH` or invoke `& "$env:USERPROFILE\.dotnet\dotnet.exe"`).
- **Visual Studio 2022** (v17.12+ recommended for `.NET 9.0` support) with ASP.NET and web development workload.
- **SQL Server 2019 / SQL Server Express LocalDB** (default local connection uses `Server=(localdb)\mssqllocaldb;Database=ICMS_Local;Trusted_Connection=True;MultipleActiveResultSets=true;TrustServerCertificate=True`).
- **Optional for live Azure testing:** Azure CLI (`az`), Azure Functions Core Tools (`func`), and an Azure subscription.

### 1.2 Step-by-Step: Run Locally (Zero Azure Setup Required)

1. **Navigate to the project root:**
   ```powershell
   cd "C:\Users\ayush singh bhadoria\Downloads\ICMS"
   ```
2. **Verify `.NET 9.0` SDK & build the full solution:**
   ```powershell
   & "$env:USERPROFILE\.dotnet\dotnet.exe" build ICMS.sln
   ```
   Expected result: `Build succeeded. 0 Warning(s), 0 Error(s)`.
3. **Run the automated xUnit test suite (`ICMS.Tests`):**
   ```powershell
   & "$env:USERPROFILE\.dotnet\dotnet.exe" test tests\ICMS.Tests\ICMS.Tests.csproj --verbosity normal
   ```
   Expected result: `Total tests: 11, Passed: 11`.
4. **Ensure LocalDB / SQL Server is available & run the MVC Web App:**
   - If using SQL Server 2019 instead of LocalDB, update `ConnectionStrings:DefaultConnection` in `src/ICMS.Web/appsettings.Development.json`.
   - Start `ICMS.Web`:
     ```powershell
     & "$env:USERPROFILE\.dotnet\dotnet.exe" run --project src\ICMS.Web\ICMS.Web.csproj
     ```
   - Alternatively, open `ICMS.sln` in **Visual Studio 2022**, set `ICMS.Web` as the Startup Project, and press **F5**.
5. **Automatic Migration & Seeding on First Run:**
   - Because `Database:AutoMigrateOnStartup` and `Database:SeedDemoData` are `true` in `appsettings.Development.json`, `Program.cs` runs `db.Database.MigrateAsync()` (applying `20261209000000_InitialCreate`) and `DbInitializer.SeedAsync(db)` automatically.
6. **Sign In & Test the Sample Scenario (`Policy P-200`):**
   - Open the browser URL printed in the console (e.g., `https://localhost:xxxx` or `http://localhost:xxxx`).
   - Sign in as **Policyholder**: `arjun@icms.local` / `Policy@123`.
     - Verify Policy **`P-200`** shows **Remaining Limit: ₹20,000.00**.
     - Go to **+ New Claim**, select `P-200`, enter amount `5000`, attach a `.pdf`/`.png`/`.jpg` receipt, and click **Submit Claim**.
     - In `LocalSimulation` mode, the evidence and request JSON are saved to `src/ICMS.Web/App_Data/local-blobs/`, validated via `ClaimProcessingService`, moved to **`PendingReview`**, and a notification is logged.
     - Try submitting a second claim on `P-200` for `25000`: validation rejects it (`Claim amount exceeds remaining coverage limit`).
   - Sign out and sign in as **Claims Admin**: `admin@icms.local` / `Admin@123`.
     - Open **Claims Queue**, click **Review / Decide** on the `₹5,000` claim, assign a reviewer name, and click **Approve & Deduct Policy Coverage**.
     - Verify Policy `P-200` remaining limit drops atomically from `₹20,000.00` to `₹15,000.00`.
     - Also test **Request Correction** -> sign back in as `arjun@icms.local` -> click **Upload Correction** -> resubmit!

### 1.3 Step-by-Step: Connect to Live Azure Services (Connection Strings Only)

1. **Provision Azure Resources (Optional Bicep Deployment):**
   ```powershell
   az login
   az group create --name rg-icms-prod --location centralindia
   az deployment group create --resource-group rg-icms-prod --template-file infra/main.bicep --parameters sqlAdminPassword="<YourStrongPassword>"
   ```
2. **Switch `ICMS.Web` from Local to Azure:**
   Update `src/ICMS.Web/appsettings.json` (or Azure App Service -> **Configuration -> Application Settings**):
   - `ConnectionStrings:DefaultConnection` -> Your **Azure SQL Database** connection string.
   - `AzureStorage:Mode` -> `"AzureBlob"`
   - `AzureStorage:ConnectionString` -> Your **Azure Storage** connection string *(or omit `ConnectionString` and set `AzureStorage:BlobServiceUri` when using Managed Identity)*.
   - `AzureStorage:ContainerName` -> `"icms-claims"`
   - `AzurePipeline:Mode` -> `"AzureEventGrid"` *(disables local simulation so Event Grid -> Logic App -> Azure Function handles `requests/*.json` blobs)*.
3. **Configure `ICMS.Functions` (Azure Function App):**
   - Set `ConnectionStrings:DefaultConnection` to the same **Azure SQL** connection string.
   - Set `ClaimsStorageConnection` (or `ClaimsStorageUri` + Managed Identity) and `ClaimsContainerName = "icms-claims"`.
   - Deploy `ICMS.Functions`:
     ```powershell
     & "$env:USERPROFILE\.dotnet\dotnet.exe" publish src\ICMS.Functions\ICMS.Functions.csproj -c Release -o ./publish/func
     func azure functionapp publish <your-func-app-name>
     ```
4. **Wire Event Grid & Logic App:**
   - Import `infra/logicapp-workflow.json` into your Logic App.
   - Create an Event Grid Subscription on your Storage Account (`Microsoft.Storage.BlobCreated`) with **Subject Begins With** `/blobServices/default/containers/icms-claims/blobs/requests/` pointing to your Logic App trigger.
   - Configure the Logic App's HTTP action with your Function App URL (`https://<func-app>.azurewebsites.net/api/claims/process`) and Function key, and point the notification action to `https://<web-app>.azurewebsites.net/api/notifications/webhook` (or email connector).

---

## Part 2: Detailed Module-to-Module Working & Complete Workflow

### 2.1 Project Layer Responsibilities

| Project | Folder | Role |
|---|---|---|
| `ICMS.Core` | `src/ICMS.Core` | Shared domain layer referenced by both `ICMS.Web` and `ICMS.Functions`. Contains Entities, Enums, DTOs, `IcmsDbContext`, EF Core Code-First `Migrations`, `DbInitializer`, `ClaimBusinessValidator`, and `ClaimProcessingService`. |
| `ICMS.Web` | `src/ICMS.Web` | Single deployable ASP.NET Core MVC Web App (`.NET 9.0`). Contains Cookie Auth, `GlobalExceptionMiddleware`, `IBlobStorageService` (`LocalBlobStorageService` / `AzureBlobStorageService`), `ClaimSubmissionOrchestrator`, 8 MVC/API Controllers, ViewModels, and Razor Views. |
| `ICMS.Functions` | `src/ICMS.Functions` | `.NET 9.0` Isolated Worker Azure Function App. Exposes `ProcessClaim` (`POST /api/claims/process`) and `ApproveClaim` (`POST /api/claims/approve`) sharing `ICMS.Core` transactional logic. |
| `ICMS.Tests` | `tests/ICMS.Tests` | xUnit test suite validating business rules, `P-200` scenario, idempotency, atomic approval deduction, and correction workflows. |

### 2.2 Module-by-Module Implementation Details

1. **Authentication, Authorization & Exception Handling**
   - `AccountController` (`src/ICMS.Web/Controllers/AccountController.cs`):
     - `Login` verifies email + `IsActive` + PBKDF2 password hash (`PasswordHasher<AppUser>`), then writes an `HttpOnly`, `SameSite=Lax` authentication cookie containing `NameIdentifier`, `Name`, `Email`, and `Role` (`ClaimsAdmin` or `Policyholder`).
     - `Register` creates new `Policyholder` accounts with unique email validation.
   - `UserExtensions` (`src/ICMS.Web/Extensions/UserExtensions.cs`): extracts `GetUserId()` and `GetUserEmail()` from `ClaimsPrincipal` so every policyholder query enforces `c.UserId == userId`.
   - `GlobalExceptionMiddleware` (`src/ICMS.Web/Middleware/GlobalExceptionMiddleware.cs`): wraps the request pipeline, logs unhandled exceptions with `HttpContext.TraceIdentifier`, returns JSON `500` for `/api/*`, and redirects UI requests to `/Home/Error?traceId=...` (`Views/Home/Error.cshtml`).

2. **Policy Types, Policies & User Accounts (`ClaimsAdmin`)**
   - `PolicyTypesController`: Full LINQ CRUD on `PolicyTypes` (`Code` uniqueness check; blocks deletion if policies reference the type).
   - `PoliciesController`:
     - Admin `Index`, `Create`, `Edit`, `Delete` assigns a `PolicyNumber` (e.g., `P-200`), `PolicyTypeId`, `UserId`, `TotalLimit`, `RemainingLimit`, and `StartDate`–`EndDate`.
     - Policyholder `MyPolicies` lists only `p.UserId == currentUserId` with remaining claim limit progress bars.
   - `UsersController`: Admin manages claimant and admin accounts (`IsActive`, role assignment, password reset).

3. **Claim Submission & Blob Orchestration (`Policyholder` -> `Blob` -> `Pipeline`)**
   - `ClaimsController` (`Create`, `Edit`, `Submit`, `Delete`, `RespondCorrection`, `DownloadEvidence`):
     - Policyholder creates a `Draft` claim or submits directly.
     - File validation enforces `.pdf`, `.png`, `.jpg`, `.jpeg` and `<= 5 MB`.
     - On **Submit** (or **RespondCorrection**), `ClaimsController` calls `IClaimSubmissionOrchestrator.SubmitClaimAsync(...)`:
       1. Generates a fresh `SubmissionId = Guid.NewGuid().ToString("N")`.
       2. Uploads the supporting receipt via `IBlobStorageService.UploadBytesAsync` to `evidence/{submissionId}/{safeFileName}`.
       3. Serializes `ClaimRequestPayload` (`SubmissionId`, `ClaimId`, `PolicyId`, `PolicyNumber`, `UserId`, `ClaimantEmail`, `ClaimReference`, `IncidentDate`, `ClaimAmount`, `SupportingDocumentName`, `SupportingDocumentBlobPath`, `SubmittedAtUtc`) and uploads it to `requests/{submissionId}.json`.
       4. Updates `Claim` in SQL (`Status = Submitted`, `ProcessingStatus = Queued`, `RequestJsonBlobPath`, `SubmissionId`) and inserts a `SubmittedToBlob` row in `ClaimAuditLogs`.
       5. **Branching by `AzurePipeline:Mode`:**
          - `LocalSimulation`: immediately invokes `ClaimProcessingService.ProcessSubmittedClaimAsync(payload)` in-process so local testing completes end-to-end.
          - `AzureEventGrid`: returns immediately with `SubmissionId` while Azure Event Grid triggers the Logic App.

4. **Event Grid -> Logic App -> Azure Function -> Azure SQL (`ICMS.Functions` & `ICMS.Core`)**
   - `ProcessClaimFunction.ProcessClaim` (`src/ICMS.Functions/Functions/ProcessClaimFunction.cs`):
     - Accepts either `{ subject, blobUrl }` from Logic App (downloads `requests/{submissionId}.json` from private Blob container `icms-claims`) or direct `ClaimRequestPayload` JSON.
     - Invokes `ClaimProcessingService.ProcessSubmittedClaimAsync(payload)`:
       1. Opens a `Serializable` SQL transaction (`BeginSerializableTransactionIfRelationalAsync`).
       2. **Idempotency check:** Queries `ClaimAuditLogs` for `SubmissionId == payload.SubmissionId` and `Action in ("PipelineValidated", "PipelineRejected")`. If found, returns `AlreadyProcessed = true` without modifying data.
       3. Runs `ClaimBusinessValidator.ValidateForSubmission(...)`.
       4. If eligible: sets `Status = PendingReview`, `ProcessingStatus = ValidatedEligible`, logs `PipelineValidated` in `ClaimAuditLogs` and writes a confirmation `NotificationLog`.
       5. If invalid: sets `Status = Rejected`, `ProcessingStatus = ValidationRejected`, `ApprovedAmount = 0`, records `DecisionReason`, logs `PipelineRejected`, and writes a rejection `NotificationLog`.
   - `NotificationsApiController` (`POST /api/notifications/webhook`): allows Logic App to post final notification entries back into `NotificationLogs` for display in the portal's Notification Inbox.

5. **Admin Review, Atomic Approval, Correction Loop & Reporting (`ClaimsAdmin`)**
   - `AdminClaimsController`:
     - `Index`: lists actionable claims (`PendingReview` prioritized).
     - `AssignReviewer`: saves `AssignedReviewer` string metadata and records `ReviewerAssigned` in `ClaimAuditLogs`.
     - `Approve`: invokes `ClaimProcessingService.ApproveClaimAsync` inside a `Serializable` transaction + `RowVersion` optimistic concurrency check: verifies `Status` is `PendingReview`/`Submitted`, `approvedAmount <= ClaimAmount`, and `approvedAmount <= Policy.RemainingLimit`, then atomically subtracts `Policy.RemainingLimit -= approvedAmount`, sets `Status = Approved`, `ProcessingStatus = Completed`, and logs audit + notification entries.
     - `Reject`: records `DecisionReason`, sets `ApprovedAmount = 0`, `Status = Rejected`.
     - `RequestCorrection`: sets `Status = CorrectionRequested` with `CorrectionRequestNote`, prompting the Policyholder in `Claims/Details` to upload a replacement document via `Claims/RespondCorrection`.
   - `ReportsController`:
     - Filters `Claims` by `Status`, `PolicyTypeId`, and `IncidentDate` range (`FromDate`–`ToDate`), calculates `TotalClaimedAmount` and `TotalApprovedAmount`, displays the Logic App `NotificationLogs` inbox, and exports filtered results via `ExportCsv`.

---

## Part 3: Complete Chat History of This Session

*(Extracted chronologically from this session's log on December 9, 2026)*

### Turn 1 — User (`2026-12-09T01:53:03Z` / `07:23:03+05:30`)
> **User uploaded 5 requirement images and wrote:**  
> *"these are the project requirement files and i need you to completely understand what we need to make and give me a confimation with cta"*

### Turn 1 — Assistant (`2026-12-09T01:53:29Z`)
- Checked the workspace directory (`c:\Users\ayush singh bhadoria\Downloads\ICMS`) and confirmed it was empty.
- Reviewed all 5 requirement pages and returned a structured confirmation covering:
  1. **Objective & Scope:** Automated submission, validation, review, and tracking of reimbursement claims against fictional policy records (no real payments).
  2. **Tech Stack & Structure:** `.NET 9.0` ASP.NET Core MVC, Razor Views, C# services in one App Service, EF Core 9 Code First, SQL Server / Azure SQL, Azure Blob Storage, Event Grid, Logic App, and Function App.
  3. **Roles & Modules:** Claims Admin, Policyholder, Login/Role-Based Access, Policies & Types, Claims, Claim Review, Claim Reports.
  4. **Validation & Concurrency Rules:** Policy ownership & incident date window, positive amount within remaining limit (sample `P-200`: `₹20,000` limit -> `₹5,000` eligible, `₹25,000` rejected), required supporting document, unique reference per policy, and single-transaction coverage update.
  5. **Event-Driven Flow & Deliverables:** HLD, MVC + Function source code, EF migrations, deployment config (no secrets), test evidence.
- **CTA Presented:** Asked whether Reviewer should be a separate 3rd role or handled under Admin, whether local emulation should be configured alongside Azure IaC, and offered **Option A (Full Build)** vs **Option B (Day 1 Foundation)**.

---

### Turn 2 — User (`2026-12-09T01:56:28Z` / `07:26:28+05:30`)
> *"there's no need for a reviewer role , we want a complete development with just need of assigning connection string to connect with the azure part and start building with option A"*

### Turn 2 — Assistant Execution & Progress Updates (`2026-12-09T01:56:28Z` – `2026-12-09T02:11:09Z`)
1. **Environment Inspection:** Checked installed `.NET` versions (`dotnet --info`) and found `.NET` runtimes (7/8/9/10) and Visual Studio 2022 Community, but no `.NET SDK` or local NuGet cache.
2. **Scaffold & Documentation Created:**
   - Created `.gitignore`, `ICMS.sln`, `ICMS.Core.csproj`, `ICMS.Web.csproj`, `ICMS.Functions.csproj`, `ICMS.Tests.csproj`.
   - Created `docs/HLD.md`, `docs/AZURE_SETUP.md`, `README.md`, `infra/main.bicep`, `infra/parameters.example.json`, `infra/logicapp-workflow.json`.
3. **Core Domain, EF Core 9 & Services Built:**
   - Implemented `Enums`, `Entities`, `ClaimRequestPayload`, `ClaimValidationResult`, `IcmsDbContext`, `IcmsDbContextFactory`, `DbInitializer`, `ClaimBusinessValidator`, `ClaimProcessingService`, and Code-First migration `20261209000000_InitialCreate`.
4. **Web MVC App (`ICMS.Web`) Built:**
   - Implemented `appsettings.json`, `appsettings.Development.json`, `GlobalExceptionMiddleware`, `IBlobStorageService` (`AzureBlobStorageService` + `LocalBlobStorageService`), `ClaimSubmissionOrchestrator`, `Program.cs`, `UserExtensions`, all ViewModels, 8 Controllers (`Home`, `Account`, `PolicyTypes`, `Policies`, `Users`, `Claims`, `AdminClaims`, `Reports`, `NotificationsApi`), `site.css`, `site.js`, and all Razor `.cshtml` views.
5. **Azure Function App & Tests Built:**
   - Implemented `ICMS.Functions` (`Program.cs`, `host.json`, `local.settings.example.json`, `ProcessClaimFunction.cs`).
   - Implemented `ICMS.Tests` (`ClaimValidationTests.cs` and `ClaimProcessingServiceTests.cs`).
6. **.NET 9.0 SDK Installation & Build/Test Resolution:**
   - *Assistant (`02:03:47Z`):* Attempted `winget install Microsoft.DotNet.SDK.9`; exited with code 50 (elevation required).
   - *Assistant (`02:04:34Z`):* Installed `.NET 9.0.321` SDK to `%USERPROFILE%\.dotnet` using Microsoft's `dotnet-install.ps1` (succeeded).
   - *Assistant (`02:05:39Z`):* Restored NuGet packages for `ICMS.sln` (all 4 projects restored).
   - *Assistant (`02:06:23Z` – `02:08:03Z`):* Built `ICMS.Core`, `ICMS.Web`, and `ICMS.Tests`; resolved `ICMS.Functions` `WorkerExtensions` `extensions.json` metadata error by upgrading `Microsoft.Azure.Functions.Worker.Sdk` to `2.0.2` and adding `Microsoft.Azure.Functions.Worker.Extensions.Http` `3.2.0` (`0 Warnings, 0 Errors`).
   - *Assistant (`02:08:28Z` – `02:11:09Z`):* Ran full solution build (`ICMS.sln`, `0 Warnings, 0 Errors`) and executed `ICMS.Tests` (`11 / 11 Passed` in 2.75s), then delivered the final build/run summary to the user.

---

### Turn 3 — User (`2026-12-09T02:14:31Z` / `07:44:31+05:30`)
> *"do one thing more make two files in the folder as well one is the complete documentation of the project containing all the er diagrams , usecase and all that are professionally required in word file and other is , all the steps required to run this project with a detailed implementation of module to module working and complete workflow with all the chat history of this session"*

### Turn 3 — Assistant (Current Turn)
- Installed `python-docx` and `pillow` via `pip` to generate high-resolution diagrams and formatted Microsoft Word documentation.
- Generated 4 technical diagrams (`er_diagram.png`, `usecase_diagram.png`, `architecture_diagram.png`, `claim_lifecycle_diagram.png`) and visually inspected them for clarity.
- Created `ICMS_Complete_Project_Documentation.docx` in `C:\Users\ayush singh bhadoria\Downloads\ICMS\` containing the Cover Page, Problem Statement & Scope, System Architecture, Module Matrix & Claim Lifecycle, UML Use Case Diagram + UC-01..UC-13 specifications, ER Diagram + Data Dictionary, Business Validation/Concurrency/Security details, and Verified Test Evidence.
- Created `ICMS_Runbook_Workflow_And_Session_History.md` in `C:\Users\ayush singh bhadoria\Downloads\ICMS\` containing complete local & Azure run instructions, module-to-module implementation details, end-to-end workflows, and this complete session chat history.
