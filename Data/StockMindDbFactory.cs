using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace StockMind.Data;

public sealed class StockMindDbFactory : IDesignTimeDbContextFactory<StockMindDb>
{
    public StockMindDb CreateDbContext(string[] args)
    {
        var configuration = WebApplication.CreateBuilder(args).Configuration;
        var connection = configuration.GetConnectionString("StockMind")
            ?? throw new InvalidOperationException("ConnectionStrings:StockMind is missing.");

        return new StockMindDb(new DbContextOptionsBuilder<StockMindDb>()
            .UseSqlServer(connection, sql => sql.MigrationsHistoryTable("__StockMindMvc2MigrationsHistory"))
            .Options);
    }
}
