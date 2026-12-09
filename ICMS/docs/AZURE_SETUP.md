# Azure Deployment & Connection Guide (Zero Secrets in Repo)

This project runs **100% locally out of the box** and connects to your live Azure environment as soon as you supply the connection strings / endpoints in App Settings (or `appsettings.Development.json` / user-secrets locally).

---

## 1. What Gets Provisioned in Azure
The template in `infra/main.bicep` provisions:
1. **Azure App Service** (hosts `ICMS.Web` + C# services + EF Core 9)
2. **Azure SQL Server & Database** (`icms-db`)
3. **Azure Storage Account** with private container `icms-claims` (`requests/` & `evidence/` virtual folders)
4. **Azure Function App** (`.NET 9.0` isolated worker hosting `ICMS.Functions`)
5. **Azure Logic App (Consumption)** using the workflow definition in `infra/logicapp-workflow.json`
6. **Azure Event Grid System Topic & Subscription** (`Microsoft.Storage.BlobCreated` filtered with `subjectBeginsWith: /blobServices/default/containers/icms-claims/blobs/requests/`)

---

## 2. Connecting the App to Azure (Only Connection Strings Needed)

### A. In `ICMS.Web` (Azure App Service -> Configuration -> Application Settings)
| Setting Key | Value |
|---|---|
| `ConnectionStrings__DefaultConnection` | Azure SQL connection string (`Server=tcp:<sql>.database.windows.net,1433;Initial Catalog=icms-db;...`) |
| `AzureStorage__Mode` | `AzureBlob` |
| `AzureStorage__ConnectionString` | Azure Storage connection string *(or omit and set `AzureStorage__BlobServiceUri` to use Managed Identity)* |
| `AzureStorage__BlobServiceUri` | `https://<storage>.blob.core.windows.net` (when using Managed Identity) |
| `AzureStorage__ContainerName` | `icms-claims` |
| `AzurePipeline__Mode` | `AzureEventGrid` *(switches off local in-process pipeline simulation so real Event Grid -> Logic App -> Function handles the blob)* |
| `AzurePipeline__FunctionBaseUrl` | `https://<func-app>.azurewebsites.net` (optional fallback) |
| `AzurePipeline__FunctionKey` | Function key (stored in Key Vault / App Settings, never committed) |

### B. In `ICMS.Functions` (Azure Function App -> Environment Variables)
| Setting Key | Value |
|---|---|
| `ConnectionStrings__DefaultConnection` | Same Azure SQL connection string |
| `AzureWebJobsStorage` | Azure Storage connection string |
| `ClaimsStorageConnection` | Azure Storage connection string (for reading request JSON blobs) |
| `ClaimsContainerName` | `icms-claims` |

---

## 3. Quick CLI Deployment Steps
```bash
# 1. Login & create resource group
az login
az group create --name rg-icms-prod --location centralindia

# 2. Deploy Bicep infrastructure (prompts or uses secure parameters)
az deployment group create \
  --resource-group rg-icms-prod \
  --template-file infra/main.bicep \
  --parameters sqlAdminPassword="<StrongPassword>"

# 3. Publish Web App (ICMS.Web)
dotnet publish src/ICMS.Web/ICMS.Web.csproj -c Release -o ./publish/web
# Deploy ./publish/web to the created App Service

# 4. Publish Function App (ICMS.Functions)
dotnet publish src/ICMS.Functions/ICMS.Functions.csproj -c Release -o ./publish/func
# Deploy ./publish/func using func azure functionapp publish <func-app-name>
```

---

## 4. Logic App Workflow Setup
1. Open the provisioned **Logic App** in Azure Portal -> Logic App Designer / Code View.
2. Paste or verify the workflow from `infra/logicapp-workflow.json`.
3. Connect the **Event Grid** trigger (`When a resource event occurs`) to the Storage Account with prefix filter `/blobServices/default/containers/icms-claims/blobs/requests/`.
4. Set the HTTP action URL to `https://<func-app>.azurewebsites.net/api/claims/process` with your Function key header (`x-functions-key`).
5. Configure the **Send an email (V2)** (or webhook/test-inbox) action for valid/invalid notifications.
