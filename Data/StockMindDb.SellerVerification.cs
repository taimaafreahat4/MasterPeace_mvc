using Microsoft.EntityFrameworkCore;
using StockMind.Models;
using StockMind.Models.Database;

namespace StockMind.Data;

public partial class StockMindDb
{
    public DbSet<SellerVerificationRequest> SellerVerificationRequests => Set<SellerVerificationRequest>();
    public DbSet<SellerVerificationDocument> SellerVerificationDocuments => Set<SellerVerificationDocument>();

    private static void ConfigureSellerVerification(ModelBuilder m)
    {
        m.Entity<SellerVerificationRequest>(e =>
        {
            e.ToTable("SellerVerificationRequests", "dbo", t => t.HasCheckConstraint("CK_SellerVerificationRequests_Status",
                "[Status] IN ('submitted','approved','changes_requested','rejected')"));
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.SellerId, x.Id });
            e.HasIndex(x => x.SellerId).IsUnique().HasFilter("[Status] = N'submitted'")
                .HasDatabaseName("IX_SellerVerificationRequests_OneSubmitted");
            e.Property(x => x.LegalBusinessName).HasMaxLength(180);
            e.Property(x => x.RegistrationNumber).HasMaxLength(80);
            e.Property(x => x.BusinessAddress).HasMaxLength(400);
            e.Property(x => x.ApplicantCapacity).HasMaxLength(20);
            e.Property(x => x.Status).HasMaxLength(20);
            e.Property(x => x.ReviewNotes).HasMaxLength(1000);
            e.HasOne(x => x.Seller).WithMany().HasForeignKey(x => x.SellerId).OnDelete(DeleteBehavior.Restrict).HasConstraintName("FK_SellerVerificationRequests_Seller");
            e.HasOne<User>().WithMany().HasForeignKey(x => x.ReviewedByUserId).OnDelete(DeleteBehavior.Restrict).HasConstraintName("FK_SellerVerificationRequests_Reviewer");
        });
        m.Entity<SellerVerificationDocument>(e =>
        {
            e.ToTable("SellerVerificationDocuments", "dbo");
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.RequestId, x.Kind }).IsUnique();
            e.Property(x => x.Kind).HasMaxLength(24);
            e.Property(x => x.FileName).HasMaxLength(100);
            e.Property(x => x.ContentType).HasMaxLength(30);
            e.HasOne(x => x.Request).WithMany(x => x.Documents).HasForeignKey(x => x.RequestId).OnDelete(DeleteBehavior.Cascade).HasConstraintName("FK_SellerVerificationDocuments_Request");
        });
    }
}
