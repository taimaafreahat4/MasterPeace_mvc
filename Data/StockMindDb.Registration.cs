using Microsoft.EntityFrameworkCore;
using StockMind.Models.Database;

namespace StockMind.Data;

public partial class StockMindDb
{
    public DbSet<RegistrationProfile> RegistrationProfiles => Set<RegistrationProfile>();
    public DbSet<GoogleAccountLink> GoogleAccountLinks => Set<GoogleAccountLink>();

    partial void OnModelCreatingPartial(ModelBuilder modelBuilder)
    {
        OnModelCreatingFinancialFeatures(modelBuilder);
        var profile = modelBuilder.Entity<RegistrationProfile>();
        profile.ToTable("RegistrationProfiles", "dbo");
        profile.HasKey(p => p.UserId);
        profile.Property(p => p.Username).HasMaxLength(40);
        profile.Property(p => p.PhotoType).HasMaxLength(20);
        profile.HasIndex(p => p.Username).IsUnique();
        profile.HasOne(p => p.User).WithOne().HasForeignKey<RegistrationProfile>(p => p.UserId).OnDelete(DeleteBehavior.NoAction);

        var google = modelBuilder.Entity<GoogleAccountLink>();
        google.ToTable("GoogleAccountLinks", "dbo");
        google.HasKey(link => link.Subject);
        google.Property(link => link.Subject).HasMaxLength(255).IsUnicode(false).UseCollation("Latin1_General_100_BIN2");
        google.HasOne(link => link.User).WithOne().HasForeignKey<GoogleAccountLink>(link => link.UserId);
    }

    private static void OnModelCreatingFinancialFeatures(ModelBuilder modelBuilder)
    {
        var statement = modelBuilder.Entity<MonthlyFinancialStatement>();
        statement.ToTable("MonthlyFinancialStatements", "dbo");
        statement.HasKey(x => x.StatementId);
        statement.Property(x => x.StatementId).HasColumnName("StatementID");
        statement.Property(x => x.SellerId).HasColumnName("SellerID");
        statement.Property(x => x.StatementMonth).HasColumnType("date");
        statement.Property(x => x.StoreNameSnapshot).HasMaxLength(180);
        statement.Property(x => x.Currency).HasColumnType("char(3)").IsUnicode(false);
        statement.Property(x => x.GrossProductSales).HasColumnType("decimal(12,2)");
        statement.Property(x => x.DiscountAmount).HasColumnType("decimal(12,2)");
        statement.Property(x => x.RefundAmount).HasColumnType("decimal(12,2)");
        statement.Property(x => x.NetProductSales).HasColumnType("decimal(12,2)");
        statement.Property(x => x.CommissionRate).HasColumnType("decimal(5,4)");
        statement.Property(x => x.CommissionAmount).HasColumnType("decimal(12,2)");
        statement.Property(x => x.SellerEarnings).HasColumnType("decimal(12,2)");
        statement.Property(x => x.SettledAmount).HasColumnType("decimal(12,2)");
        statement.Property(x => x.OutstandingAmount).HasColumnType("decimal(12,2)");
        statement.Property(x => x.StatementStatus).HasMaxLength(24);
        statement.HasIndex(x => new { x.SellerId, x.StatementMonth }).IsUnique();
        statement.HasOne<SellerProfile>().WithMany().HasForeignKey(x => x.SellerId).OnDelete(DeleteBehavior.NoAction);

        var entry = modelBuilder.Entity<MarketplaceCommissionEntry>();
        entry.ToTable("MarketplaceCommissionEntries", "dbo");
        entry.HasKey(x => x.CommissionEntryId);
        entry.Property(x => x.CommissionEntryId).HasColumnName("CommissionEntryID");
        entry.Property(x => x.SellerId).HasColumnName("SellerID");
        entry.Property(x => x.StatementId).HasColumnName("StatementID");
        entry.Property(x => x.OrderId).HasColumnName("OrderID");
        entry.Property(x => x.OrderItemId).HasColumnName("OrderItemID");
        entry.Property(x => x.ProductId).HasColumnName("ProductID");
        entry.Property(x => x.SourcePaymentId).HasColumnName("SourcePaymentID");
        entry.Property(x => x.RelatedEntryId).HasColumnName("RelatedEntryID");
        entry.Property(x => x.IdempotencyKey).HasMaxLength(180);
        entry.Property(x => x.EntryType).HasMaxLength(16);
        entry.Property(x => x.StoreNameSnapshot).HasMaxLength(180);
        entry.Property(x => x.ProductNameSnapshot).HasMaxLength(200);
        entry.Property(x => x.Currency).HasColumnType("char(3)").IsUnicode(false);
        entry.Property(x => x.PaymentStatusSnapshot).HasMaxLength(25);
        entry.Property(x => x.SettlementMonth).HasColumnType("date");
        entry.Property(x => x.CreatedByUserId).HasColumnName("CreatedByUserID");
        entry.Property(x => x.UnitPrice).HasColumnType("decimal(12,2)");
        entry.Property(x => x.GrossProductSales).HasColumnType("decimal(12,2)");
        entry.Property(x => x.DiscountAmount).HasColumnType("decimal(12,2)");
        entry.Property(x => x.RefundAmount).HasColumnType("decimal(12,2)");
        entry.Property(x => x.NetProductSales).HasColumnType("decimal(12,2)");
        entry.Property(x => x.CommissionRate).HasColumnType("decimal(5,4)");
        entry.Property(x => x.CommissionAmount).HasColumnType("decimal(12,2)");
        entry.Property(x => x.SellerEarnings).HasColumnType("decimal(12,2)");
        entry.HasIndex(x => x.IdempotencyKey).IsUnique();
        entry.HasIndex(x => new { x.SellerId, x.SettlementMonth, x.EligibilityAt });
        entry.HasOne<SellerProfile>().WithMany().HasForeignKey(x => x.SellerId).OnDelete(DeleteBehavior.NoAction);
        entry.HasOne<MonthlyFinancialStatement>().WithMany().HasForeignKey(x => x.StatementId).OnDelete(DeleteBehavior.NoAction);
        entry.HasOne<Order>().WithMany().HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.NoAction);
        entry.HasOne<OrderItem>().WithMany().HasForeignKey(x => x.OrderItemId).OnDelete(DeleteBehavior.NoAction);
        entry.HasOne<Product>().WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.NoAction);
        entry.HasOne<Payment>().WithMany().HasForeignKey(x => x.SourcePaymentId).OnDelete(DeleteBehavior.NoAction);
        entry.HasOne<MarketplaceCommissionEntry>().WithMany().HasForeignKey(x => x.RelatedEntryId).OnDelete(DeleteBehavior.NoAction);
        entry.HasOne<User>().WithMany().HasForeignKey(x => x.CreatedByUserId).OnDelete(DeleteBehavior.NoAction);

        var receipt = modelBuilder.Entity<SettlementReceipt>();
        receipt.ToTable("SettlementReceipts", "dbo");
        receipt.HasKey(x => x.SettlementReceiptId);
        receipt.Property(x => x.SettlementReceiptId).HasColumnName("SettlementReceiptID");
        receipt.Property(x => x.StatementId).HasColumnName("StatementID");
        receipt.Property(x => x.Currency).HasColumnType("char(3)").IsUnicode(false);
        receipt.Property(x => x.Amount).HasColumnType("decimal(12,2)");
        receipt.Property(x => x.PaymentMethod).HasMaxLength(40);
        receipt.Property(x => x.ExternalReference).HasMaxLength(180);
        receipt.Property(x => x.ReceiptStatus).HasMaxLength(16);
        receipt.Property(x => x.Notes).HasMaxLength(1000);
        receipt.Property(x => x.RecordedByUserId).HasColumnName("RecordedByUserID");
        receipt.Property(x => x.ConfirmedByUserId).HasColumnName("ConfirmedByUserID");
        receipt.HasIndex(x => new { x.StatementId, x.ReceiptStatus, x.RecordedAt });
        receipt.HasOne<MonthlyFinancialStatement>().WithMany().HasForeignKey(x => x.StatementId).OnDelete(DeleteBehavior.NoAction);
        receipt.HasOne<User>().WithMany().HasForeignKey(x => x.RecordedByUserId).OnDelete(DeleteBehavior.NoAction);
        receipt.HasOne<User>().WithMany().HasForeignKey(x => x.ConfirmedByUserId).OnDelete(DeleteBehavior.NoAction);

        var conversation = modelBuilder.Entity<SellerConversation>();
        conversation.ToTable("SellerConversations", "dbo");
        conversation.HasKey(x => x.ConversationId);
        conversation.Property(x => x.ConversationId).HasColumnName("ConversationID");
        conversation.Property(x => x.SellerId).HasColumnName("SellerID");
        conversation.Property(x => x.AssignedAdminUserId).HasColumnName("AssignedAdminUserID");
        conversation.Property(x => x.RelatedStatementId).HasColumnName("RelatedStatementID");
        conversation.Property(x => x.RelatedOrderId).HasColumnName("RelatedOrderID");
        conversation.Property(x => x.RelatedProductId).HasColumnName("RelatedProductID");
        conversation.Property(x => x.Subject).HasMaxLength(180);
        conversation.Property(x => x.Category).HasMaxLength(32);
        conversation.Property(x => x.ConversationStatus).HasMaxLength(24);
        conversation.HasIndex(x => new { x.SellerId, x.ConversationStatus, x.UpdatedAt });
        conversation.HasOne<SellerProfile>().WithMany().HasForeignKey(x => x.SellerId).OnDelete(DeleteBehavior.NoAction);
        conversation.HasOne<User>().WithMany().HasForeignKey(x => x.AssignedAdminUserId).OnDelete(DeleteBehavior.NoAction);
        conversation.HasOne<MonthlyFinancialStatement>().WithMany().HasForeignKey(x => x.RelatedStatementId).OnDelete(DeleteBehavior.NoAction);
        conversation.HasOne<Order>().WithMany().HasForeignKey(x => x.RelatedOrderId).OnDelete(DeleteBehavior.NoAction);
        conversation.HasOne<Product>().WithMany().HasForeignKey(x => x.RelatedProductId).OnDelete(DeleteBehavior.NoAction);

        var message = modelBuilder.Entity<SellerConversationMessage>();
        message.ToTable("SellerConversationMessages", "dbo");
        message.HasKey(x => x.MessageId);
        message.Property(x => x.MessageId).HasColumnName("MessageID");
        message.Property(x => x.ConversationId).HasColumnName("ConversationID");
        message.Property(x => x.SenderUserId).HasColumnName("SenderUserID");
        message.Property(x => x.SenderRole).HasMaxLength(12);
        message.Property(x => x.MessageContent).HasMaxLength(4000);
        message.HasIndex(x => new { x.ConversationId, x.SentAt });
        message.HasOne<SellerConversation>().WithMany().HasForeignKey(x => x.ConversationId).OnDelete(DeleteBehavior.NoAction);
        message.HasOne<User>().WithMany().HasForeignKey(x => x.SenderUserId).OnDelete(DeleteBehavior.NoAction);
    }
}
