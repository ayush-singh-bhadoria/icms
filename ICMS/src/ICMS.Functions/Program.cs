using Azure.Identity;
using Azure.Storage.Blobs;
using ICMS.Core.Data;
using ICMS.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

var host = new HostBuilder()
    .ConfigureFunctionsWebApplication()
    .ConfigureServices((context, services) =>
    {
        var config = context.Configuration;
        var connectionString = config.GetConnectionString("DefaultConnection")
            ?? config["DefaultConnection"]
            ?? throw new InvalidOperationException("SQL ConnectionString 'DefaultConnection' is missing.");

        services.AddDbContext<IcmsDbContext>(options =>
            options.UseSqlServer(connectionString));

        services.AddScoped<ClaimProcessingService>();

        services.AddSingleton(sp =>
        {
            var blobConn = config["ClaimsStorageConnection"] ?? config["AzureWebJobsStorage"];
            if (!string.IsNullOrWhiteSpace(blobConn) && !blobConn.StartsWith("UseDevelopmentStorage", StringComparison.OrdinalIgnoreCase))
            {
                return new BlobServiceClient(blobConn);
            }

            var blobUri = config["ClaimsStorageUri"];
            if (!string.IsNullOrWhiteSpace(blobUri))
            {
                return new BlobServiceClient(new Uri(blobUri), new DefaultAzureCredential());
            }

            return new BlobServiceClient("UseDevelopmentStorage=true");
        });
    })
    .Build();

host.Run();
