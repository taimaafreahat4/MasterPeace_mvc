using Microsoft.EntityFrameworkCore;
using StockMind.Models.Database;

namespace StockMind.Data;

public partial class StockMindDb
{
    public DbSet<SellerPayout> SellerPayouts => Set<SellerPayout>();
    private static void ConfigurePayouts(ModelBuilder modelBuilder)
    {
        var p = modelBuilder.Entity<SellerPayout>();
        p.ToTable("SellerPayouts", "dbo");
        p.HasKey(x => x.Id);
        p.HasIndex(x => new { x.StatementId, x.Environment }).IsUnique().HasFilter("[TestDay] IS NULL");
        p.HasIndex(x => new { x.StatementId, x.Environment, x.TestDay }).IsUnique().HasFilter("[TestDay] IS NOT NULL");
        p.Property(x => x.TestDay).HasColumnType("date");
        p.Property(x => x.SalesSnapshot).HasPrecision(12, 2);
        p.Property(x => x.CommissionSnapshot).HasPrecision(12, 2);
        p.HasIndex(x => x.BatchId).IsUnique().HasFilter("[BatchId] IS NOT NULL");
        p.Property(x => x.RecipientEmail).HasMaxLength(255);
        p.Property(x => x.JodAmount).HasPrecision(12, 2);
        p.Property(x => x.Amount).HasPrecision(12, 2);
        p.Property(x => x.Currency).HasMaxLength(3);
        p.Property(x => x.Environment).HasMaxLength(12);
        p.Property(x => x.Status).HasMaxLength(24);
        p.Property(x => x.BatchId).HasMaxLength(64);
        p.Property(x => x.ItemId).HasMaxLength(64);
        p.Property(x => x.ReceiptEmailState).HasMaxLength(16);
        p.HasOne<MonthlyFinancialStatement>().WithMany().HasForeignKey(x => x.StatementId).OnDelete(DeleteBehavior.NoAction);
        p.HasOne<SellerProfile>().WithMany().HasForeignKey(x => x.SellerId).OnDelete(DeleteBehavior.NoAction);
    }
}
