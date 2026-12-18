using Microsoft.EntityFrameworkCore;
using StockMind.Models;

namespace StockMind.Data;
public partial class StockMindDb
{
    public DbSet<DeliveryReceipt> DeliveryReceipts => Set<DeliveryReceipt>();
    public DbSet<DeliveryOtp> DeliveryOtps => Set<DeliveryOtp>();
    public DbSet<DeliveryAuditLog> DeliveryAuditLogs => Set<DeliveryAuditLog>();
    public DbSet<DeliveryIssue> DeliveryIssues => Set<DeliveryIssue>();
    public DbSet<DeliveryTicketMessage> DeliveryTicketMessages => Set<DeliveryTicketMessage>();
    public DbSet<DeliveryEmail> DeliveryEmails => Set<DeliveryEmail>();
    private static void ConfigureDelivery(ModelBuilder m)
    {
        m.Entity<Models.Database.Order>().ToTable("Orders",t=>{t.HasTrigger("TR_Orders_SignedDelivery");t.UseSqlOutputClause(false);});
        m.Entity<DeliveryReceipt>(e => {
            e.ToTable("DeliveryReceipts", t => { t.HasTrigger("TR_DeliveryReceipts_Immutable"); t.UseSqlOutputClause(false); });
            e.HasKey(x => x.Id); e.HasIndex(x => x.OrderId).IsUnique();
            e.HasIndex(x => x.VerificationCode).IsUnique();
            e.Property(x => x.Status).HasMaxLength(20);
            e.Property(x => x.VerificationCode).HasMaxLength(48);
            e.Property(x => x.DocumentHash).HasMaxLength(64);
            e.Property(x => x.ServerSignature).HasMaxLength(512);
            e.Property(x => x.SigningKeyId).HasMaxLength(100);
            e.Property(x => x.IpAddress).HasMaxLength(64); e.Property(x => x.UserAgent).HasMaxLength(512);
            e.Property(x => x.GeoLat).HasPrecision(10,7); e.Property(x => x.GeoLng).HasPrecision(10,7);
            e.Property(x => x.RowVersion).IsRowVersion();
            e.HasOne<Models.Database.Order>().WithMany().HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Models.Database.User>().WithMany().HasForeignKey(x => x.BuyerId).OnDelete(DeleteBehavior.Restrict);
        });
        m.Entity<DeliveryOtp>(e => {
            e.HasKey(x => x.Id); e.HasIndex(x => new {x.UserId, x.CreatedAtUtc});
            e.HasIndex(x => new {x.Ip, x.CreatedAtUtc});
            e.Property(x => x.CodeHash).HasMaxLength(32); e.Property(x => x.Salt).HasMaxLength(32);
            e.Property(x => x.TokenHash).HasMaxLength(64); e.Property(x => x.SessionHash).HasMaxLength(64);
            e.Property(x => x.Channel).HasMaxLength(20); e.Property(x => x.Ip).HasMaxLength(64);
            e.Property(x => x.MaskedTarget).HasMaxLength(255);
            e.HasOne<DeliveryReceipt>().WithMany().HasForeignKey(x => x.ReceiptId).OnDelete(DeleteBehavior.Restrict);
        });
        m.Entity<DeliveryAuditLog>(e => {
            e.ToTable("DeliveryAuditLogs", t => { t.HasTrigger("TR_DeliveryAuditLogs_AppendOnly"); t.UseSqlOutputClause(false); });
            e.HasKey(x => x.Id); e.HasIndex(x => new {x.ReceiptId,x.CreatedAtUtc});
            e.Property(x => x.Action).HasMaxLength(64); e.Property(x => x.ActorRole).HasMaxLength(20);
            e.Property(x => x.Ip).HasMaxLength(64); e.Property(x => x.UserAgent).HasMaxLength(512);
            e.HasOne<DeliveryReceipt>().WithMany().HasForeignKey(x => x.ReceiptId).OnDelete(DeleteBehavior.Restrict);
        });
        m.Entity<DeliveryIssue>(e => {
            e.HasKey(x => x.Id); e.Property(x => x.Status).HasMaxLength(20);
            e.HasOne<DeliveryReceipt>().WithMany().HasForeignKey(x => x.ReceiptId).OnDelete(DeleteBehavior.Restrict);
        });
        m.Entity<DeliveryTicketMessage>(e => {
            e.HasKey(x => x.Id); e.Property(x => x.Message).HasMaxLength(2000); e.Property(x => x.ActorRole).HasMaxLength(20);
            e.HasOne<DeliveryIssue>().WithMany().HasForeignKey(x => x.IssueId).OnDelete(DeleteBehavior.Restrict);
        });
        m.Entity<DeliveryEmail>(e => { e.HasKey(x => x.Id); e.HasIndex(x => x.ReceiptId).IsUnique();
            e.HasOne<DeliveryReceipt>().WithMany().HasForeignKey(x => x.ReceiptId).OnDelete(DeleteBehavior.Restrict); });
    }
    private void GuardDeliveryEvidence()
    {
        foreach (var entry in ChangeTracker.Entries<DeliveryReceipt>())
            if (entry.State is EntityState.Modified or EntityState.Deleted
                && entry.OriginalValues.GetValue<string>(nameof(DeliveryReceipt.Status)) == "Signed")
                throw new InvalidOperationException("Signed delivery evidence is immutable.");
        foreach (var entry in ChangeTracker.Entries<DeliveryAuditLog>())
            if (entry.State is EntityState.Modified or EntityState.Deleted)
                throw new InvalidOperationException("Delivery audit records are append-only.");
    }
    public override int SaveChanges(bool acceptAllChangesOnSuccess) { GuardDeliveryEvidence(); return base.SaveChanges(acceptAllChangesOnSuccess); }
    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    { GuardDeliveryEvidence(); return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken); }
}
