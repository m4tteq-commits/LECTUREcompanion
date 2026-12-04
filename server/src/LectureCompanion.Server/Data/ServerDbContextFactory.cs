using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace LectureCompanion.Server.Data;

/// <summary>
/// Design-time factory so migrations can be generated without a running
/// PostgreSQL and without real credentials.
/// </summary>
public sealed class ServerDbContextFactory : IDesignTimeDbContextFactory<ServerDbContext>
{
    public ServerDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<ServerDbContext>()
            .UseNpgsql(ServerDbContext.DefaultLocalConnectionString)
            .Options;
        return new ServerDbContext(options);
    }
}
