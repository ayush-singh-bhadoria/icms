using ICMS.Core.Data;
using ICMS.Core.Services;
using ICMS.Web.Middleware;
using ICMS.Web.Services;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllersWithViews();

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? throw new InvalidOperationException("Connection string 'DefaultConnection' is not configured.");

builder.Services.AddDbContext<IcmsDbContext>(options =>
    options.UseSqlServer(connectionString));

builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.LoginPath = "/Account/Login";
        options.AccessDeniedPath = "/Home/AccessDenied";
        options.ExpireTimeSpan = TimeSpan.FromHours(8);
        options.SlidingExpiration = true;
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Lax;
    });

builder.Services.AddAuthorization();

var storageMode = builder.Configuration["AzureStorage:Mode"] ?? "Local";
var hasBlobConfig = !string.IsNullOrWhiteSpace(builder.Configuration["AzureStorage:ConnectionString"])
    || !string.IsNullOrWhiteSpace(builder.Configuration["AzureStorage:BlobServiceUri"]);

if (string.Equals(storageMode, "AzureBlob", StringComparison.OrdinalIgnoreCase) || hasBlobConfig)
{
    builder.Services.AddSingleton<IBlobStorageService, AzureBlobStorageService>();
}
else
{
    builder.Services.AddSingleton<IBlobStorageService, LocalBlobStorageService>();
}

builder.Services.AddScoped<ClaimProcessingService>();
builder.Services.AddScoped<IClaimSubmissionOrchestrator, ClaimSubmissionOrchestrator>();

var app = builder.Build();

app.UseMiddleware<GlobalExceptionMiddleware>();

if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();

app.UseRouting();

app.UseAuthentication();
app.UseAuthorization();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

// Auto-apply EF Core migrations and seed sample data (Policy P-200, demo accounts) when enabled
if (app.Configuration.GetValue<bool>("Database:AutoMigrateOnStartup"))
{
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<IcmsDbContext>();
    await db.Database.MigrateAsync();

    if (app.Configuration.GetValue<bool>("Database:SeedDemoData"))
    {
        await DbInitializer.SeedAsync(db);
    }
}

app.Run();
