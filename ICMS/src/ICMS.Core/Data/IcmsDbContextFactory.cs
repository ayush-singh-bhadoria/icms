using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace ICMS.Core.Data;

/// <summary>
/// Design-time factory for EF Core CLI migrations and Visual Studio Package Manager Console.
/// </summary>
public class IcmsDbContextFactory : IDesignTimeDbContextFactory<IcmsDbContext>
{
    public IcmsDbContext CreateDbContext(string[] args)
    {
        var optionsBuilder = new DbContextOptionsBuilder<IcmsDbContext>();
        var connectionString = Environment.GetEnvironmentVariable("ICMS_DESIGN_CONNECTION")
            ?? "Server=(localdb)\\mssqllocaldb;Database=ICMS_Local;Trusted_Connection=True;MultipleActiveResultSets=true;TrustServerCertificate=True";

        optionsBuilder.UseSqlServer(connectionString);
        return new IcmsDbContext(optionsBuilder.Options);
    }
}
