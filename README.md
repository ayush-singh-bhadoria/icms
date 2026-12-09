# Insurance Claim Management System (ICMS)

A complete **.NET 9.0 ASP.NET Core MVC + Entity Framework Core 9 + Azure Event-Driven** Insurance Claim Management System.

## Architecture Overview
- **`src/ICMS.Core`**: Shared domain entities, EF Core 9 `IcmsDbContext`, Code-First migrations, business validation engine, and transactional claim processing service.
- **`src/ICMS.Web`**: ASP.NET Core MVC (`.NET 9.0`) application with Razor Views, Cookie Auth, Role-based Authorization (`ClaimsAdmin`, `Policyholder`), Global Exception Middleware, Blob Storage abstraction (`Local` or `AzureBlob`), and submission orchestrator.
- **`src/ICMS.Functions`**: `.NET 9.0` Azure Functions isolated worker (`ProcessClaimFunction`, `ApproveClaimFunction`) invoked by Logic App to validate and persist claim decisions idempotently to Azure SQL.
- **`tests/ICMS.Tests`**: xUnit unit and integration tests covering all business validation rules, `P-200` sample scenario (`₹5,000` eligible vs. `₹25,000` rejected), idempotency, and transactional coverage deduction.
- **`infra/`**: Azure Bicep deployment template & Logic App workflow definition (no secrets committed).
- **`docs/`**: High-Level Design (`docs/HLD.md`) and Azure Connection/Deployment Guide (`docs/AZURE_SETUP.md`).

## Running Locally
1. Ensure **.NET 9.0 SDK** and **SQL Server / LocalDB** are installed (or open `ICMS.sln` in **Visual Studio 2022**).
2. Update `ConnectionStrings:DefaultConnection` in `src/ICMS.Web/appsettings.Development.json` if using a custom SQL Server 2019 instance (defaults to `(localdb)\mssqllocaldb`).
3. Run the web app:
   ```bash
   dotnet run --project src/ICMS.Web
   ```
   On startup in Development, EF Core automatically applies migrations and seeds demo accounts and sample Policy `P-200` (`₹20,000` remaining limit).
4. **Demo Credentials** (Development seed):
   - **Claims Admin:** `admin@icms.local` / `Admin@123`
   - **Policyholder:** `arjun@icms.local` / `Policy@123` (assigned Policy `P-200` with `₹20,000` limit)

## Connecting to Azure
Just assign your Azure SQL and Azure Blob Storage connection strings (and set `AzureStorage:Mode = "AzureBlob"` and `AzurePipeline:Mode = "AzureEventGrid"`) in App Settings or `appsettings.json`. See [docs/AZURE_SETUP.md](docs/AZURE_SETUP.md).
