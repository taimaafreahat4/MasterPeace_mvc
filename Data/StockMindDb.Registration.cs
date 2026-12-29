using Microsoft.EntityFrameworkCore;
using StockMind.Models.Database;

namespace StockMind.Data;

public partial class StockMindDb
{
    public DbSet<RegistrationProfile> RegistrationProfiles => Set<RegistrationProfile>();
    public DbSet<GoogleAccountLink> GoogleAccountLinks => Set<GoogleAccountLink>();
    public DbSet<PasswordResetToken> PasswordResetTokens => Set<PasswordResetToken>();
    public DbSet<CustomerAIConversation> CustomerAIConversations => Set<CustomerAIConversation>();
    public DbSet<CustomerAIMessage> CustomerAIMessages => Set<CustomerAIMessage>();
    public DbSet<CustomerAIAttachment> CustomerAIAttachments => Set<CustomerAIAttachment>();
    public DbSet<CustomerAIProductResult> CustomerAIProductResults => Set<CustomerAIProductResult>();
    public DbSet<CustomerAIGeneratedImage> CustomerAIGeneratedImages => Set<CustomerAIGeneratedImage>();
    public DbSet<CustomerAIFeedback> CustomerAIFeedback => Set<CustomerAIFeedback>();

    partial void OnModelCreatingPartial(ModelBuilder modelBuilder)
    {
        ConfigureDelivery(modelBuilder);
        ConfigurePayouts(modelBuilder);
        ConfigureSellerVerification(modelBuilder);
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

        var resetToken = modelBuilder.Entity<PasswordResetToken>();
        resetToken.ToTable("PasswordResetTokens", "dbo");
        resetToken.HasKey(token => token.PasswordResetTokenId);
        resetToken.Property(token => token.PasswordResetTokenId).HasColumnName("PasswordResetTokenID");
        resetToken.Property(token => token.TokenHash).HasMaxLength(64).IsUnicode(false)
            .UseCollation("Latin1_General_100_BIN2");
        resetToken.Property(token => token.ExpiresAt).HasColumnType("datetime2");
        resetToken.Property(token => token.CreatedAt).HasColumnType("datetime2")
            .HasDefaultValueSql("(sysutcdatetime())");
        resetToken.Property(token => token.UsedAt).HasColumnType("datetime2");
        resetToken.HasIndex(token => token.TokenHash).IsUnique();
        resetToken.HasIndex(token => new { token.UserId, token.ExpiresAt });
        resetToken.HasIndex(token => token.UserId).IsUnique()
            .HasDatabaseName("IX_PasswordResetTokens_UserId_Unused")
            .HasFilter("[UsedAt] IS NULL");
        resetToken.HasOne(token => token.User).WithMany().HasForeignKey(token => token.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        var conversation = modelBuilder.Entity<CustomerAIConversation>();
        conversation.ToTable("CustomerAIConversations", "dbo");
        conversation.HasKey(x => x.ConversationId);
        conversation.Property(x => x.ConversationId).HasColumnName("ConversationID");
        conversation.Property(x => x.UserId).HasColumnName("UserID");
        conversation.Property(x => x.GuestSessionId).HasMaxLength(120);
        conversation.Property(x => x.Title).HasMaxLength(180);
        conversation.Property(x => x.CreatedAt).HasDefaultValueSql("(sysutcdatetime())");
        conversation.Property(x => x.UpdatedAt).HasDefaultValueSql("(sysutcdatetime())");
        conversation.HasIndex(x => new { x.UserId, x.UpdatedAt });
        conversation.HasIndex(x => new { x.GuestSessionId, x.UpdatedAt });
        conversation.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);

        var message = modelBuilder.Entity<CustomerAIMessage>();
        message.ToTable("CustomerAIMessages", "dbo");
        message.HasKey(x => x.MessageId);
        message.Property(x => x.MessageId).HasColumnName("MessageID");
        message.Property(x => x.ConversationId).HasColumnName("ConversationID");
        message.Property(x => x.Role).HasMaxLength(20);
        message.Property(x => x.Content).HasMaxLength(30000);
        message.Property(x => x.Intent).HasMaxLength(40);
        message.Property(x => x.Model).HasMaxLength(180);
        message.Property(x => x.Status).HasMaxLength(20);
        message.Property(x => x.CreatedAt).HasDefaultValueSql("(sysutcdatetime())");
        message.HasIndex(x => new { x.ConversationId, x.CreatedAt });
        message.HasOne(x => x.Conversation).WithMany(x => x.Messages).HasForeignKey(x => x.ConversationId).OnDelete(DeleteBehavior.Cascade);

        var attachment = modelBuilder.Entity<CustomerAIAttachment>();
        attachment.ToTable("CustomerAIAttachments", "dbo");
        attachment.HasKey(x => x.AttachmentId);
        attachment.Property(x => x.AttachmentId).HasColumnName("AttachmentID");
        attachment.Property(x => x.MessageId).HasColumnName("MessageID");
        attachment.Property(x => x.StorageKey).HasMaxLength(300);
        attachment.Property(x => x.MimeType).HasMaxLength(80);
        attachment.Property(x => x.CreatedAt).HasDefaultValueSql("(sysutcdatetime())");
        attachment.HasIndex(x => x.MessageId);
        attachment.HasOne(x => x.Message).WithMany(x => x.Attachments).HasForeignKey(x => x.MessageId).OnDelete(DeleteBehavior.Cascade);

        var result = modelBuilder.Entity<CustomerAIProductResult>();
        result.ToTable("CustomerAIProductResults", "dbo");
        result.HasKey(x => x.ResultId);
        result.Property(x => x.ResultId).HasColumnName("ResultID");
        result.Property(x => x.MessageId).HasColumnName("MessageID");
        result.Property(x => x.ProductId).HasColumnName("ProductID");
        result.Property(x => x.RankingScore).HasColumnType("decimal(8,5)");
        result.Property(x => x.MatchReasons).HasMaxLength(1000);
        result.HasIndex(x => new { x.MessageId, x.ProductId }).IsUnique();
        result.HasOne(x => x.Message).WithMany(x => x.ProductResults).HasForeignKey(x => x.MessageId).OnDelete(DeleteBehavior.Cascade);
        result.HasOne(x => x.Product).WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.NoAction);

        var generated = modelBuilder.Entity<CustomerAIGeneratedImage>();
        generated.ToTable("CustomerAIGeneratedImages", "dbo");
        generated.HasKey(x => x.GeneratedImageId);
        generated.Property(x => x.GeneratedImageId).HasColumnName("GeneratedImageID");
        generated.Property(x => x.MessageId).HasColumnName("MessageID");
        generated.Property(x => x.StorageKey).HasMaxLength(300);
        generated.Property(x => x.Prompt).HasMaxLength(10000);
        generated.Property(x => x.Model).HasMaxLength(180);
        generated.Property(x => x.CreatedAt).HasDefaultValueSql("(sysutcdatetime())");
        generated.HasIndex(x => x.MessageId);
        generated.HasOne(x => x.Message).WithMany(x => x.GeneratedImages).HasForeignKey(x => x.MessageId).OnDelete(DeleteBehavior.Cascade);

        var feedback = modelBuilder.Entity<CustomerAIFeedback>();
        feedback.ToTable("CustomerAIFeedback", "dbo");
        feedback.HasKey(x => x.FeedbackId);
        feedback.Property(x => x.FeedbackId).HasColumnName("FeedbackID");
        feedback.Property(x => x.MessageId).HasColumnName("MessageID");
        feedback.Property(x => x.UserId).HasColumnName("UserID");
        feedback.Property(x => x.Comment).HasMaxLength(2000);
        feedback.Property(x => x.CreatedAt).HasDefaultValueSql("(sysutcdatetime())");
        feedback.HasIndex(x => new { x.MessageId, x.UserId });
        feedback.HasOne(x => x.Message).WithMany().HasForeignKey(x => x.MessageId).OnDelete(DeleteBehavior.Cascade);
        feedback.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.NoAction);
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

        var commissionPayment = modelBuilder.Entity<CommissionPaymentBatch>();
        commissionPayment.ToTable("CommissionPaymentBatches", "dbo");
        commissionPayment.HasKey(x => x.CommissionPaymentBatchId);
        commissionPayment.Property(x => x.CommissionPaymentBatchId).HasColumnName("CommissionPaymentBatchID");
        commissionPayment.Property(x => x.SellerId).HasColumnName("SellerID");
        commissionPayment.Property(x => x.JodAmount).HasColumnType("decimal(12,2)");
        commissionPayment.Property(x => x.PayPalAmount).HasColumnType("decimal(12,2)");
        commissionPayment.Property(x => x.PayPalCurrency).HasColumnType("char(3)").IsUnicode(false);
        commissionPayment.Property(x => x.PaymentStatus).HasMaxLength(24);
        commissionPayment.Property(x => x.PayPalOrderId).HasMaxLength(64).IsUnicode(false);
        commissionPayment.Property(x => x.PayPalCaptureId).HasMaxLength(64).IsUnicode(false);
        commissionPayment.HasIndex(x => x.PayPalOrderId).IsUnique().HasFilter("[PayPalOrderId] IS NOT NULL");
        commissionPayment.HasIndex(x => x.PayPalCaptureId).IsUnique().HasFilter("[PayPalCaptureId] IS NOT NULL");
        commissionPayment.HasIndex(x => new { x.SellerId, x.PaymentStatus, x.CreatedAtUtc });
        commissionPayment.HasOne<SellerProfile>().WithMany().HasForeignKey(x => x.SellerId).OnDelete(DeleteBehavior.NoAction);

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
