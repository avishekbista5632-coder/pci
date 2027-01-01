using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using PCI.Infrastructure.Persistence;

namespace PCI.Infrastructure.Persistence;

public class PciDbContextFactory : IDesignTimeDbContextFactory<PciDbContext>
{
    public PciDbContext CreateDbContext(string[] args)
    {
        var connStr = Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection")
            ?? "Host=127.0.0.1;Port=55432;Database=pci_db;Username=pci_user;Password=change_me_dev_password";

        var optionsBuilder = new DbContextOptionsBuilder<PciDbContext>();
        optionsBuilder.UseNpgsql(connStr);
        return new PciDbContext(optionsBuilder.Options);
    }
}
