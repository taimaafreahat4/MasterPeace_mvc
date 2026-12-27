# Documentation evidence map

Every claim is based on repository artifacts listed below. Rows marked as unknown are explicitly not asserted as completed facts. Source locations are relative to the repository root.

| Claim group | Primary evidence | Report location |
|---|---|---|
| Project description, scope and roles | `README.md`; `StockMind.csproj`; controller/view tree. | Sections 1, 4 |
| Routes/pages and access | `Controllers/*.cs`; `Views/**/*.cshtml`; `Program.cs` default route and legacy alias map. | Section 2; Section 7; Appendix inventory |
| User stories and functional requirements | `Controllers/`; `Views/`; `Models/`; corresponding test classes in `Tests/StockMind.PasswordRecovery.Tests/`. | Tables 2.2–2.4 |
| Architecture | `Program.cs`; `Controllers/`; `Services/`; `Data/StockMindDb.cs`; `Models/Database/`. | Figures 3.1–3.6 |
| Entity and field inventory | `Data/StockMindDb.cs`; `Models/Database/*.cs`; `Models/SellerMarketplace.cs`; `docs/_work/repo_scan.txt`. | Table 3.1 and `INVENTORY.md` |
| Exact libraries/versions | `StockMind.csproj`; `Tests/StockMind.PasswordRecovery.Tests/StockMind.PasswordRecovery.Tests.csproj`; `.config/dotnet-tools.json`. | Table 4.1 |
| Module behavior and status | Relevant `Controllers/`, `Services/`, `Views/`, provider configuration in `Program.cs` and `appsettings.Local.example.json`. | Table 4.2 |
| Password reset controls | `Controllers/AccountController.cs`; `Models/Database/PasswordResetToken.cs`; `Tests/StockMind.PasswordRecovery.Tests/PasswordRecoveryIntegrationTests.cs`. | FR-03; TC-A11–A16 |
| Delivery OTP/signature evidence | `Controllers/DeliveryController.cs`; `Services/Delivery*`; `Models/Database/` delivery entities; `DeliveryTests.cs`. | FR-22; TC-A03–A07 |
| Whole-lot pricing | `Models/Database/Listing.cs`; `Models/Database/OrderItem.cs`; `CartController.cs`; `WholeLotPricingTests.cs`. | FR-05/10; Figure 3.2 |
| Purchase decisions and forecast | Purchase/forecast controller and service files; `PurchaseDecisionTests.cs`; `DemandForecastTests.cs`. | FR-14/15; TC-A08–A10 and TC-A20–A33 |
| Customer AI | `CustomerAIController.cs`; `CustomerAIService*.cs`; `CustomerAIProviders.cs`; `CustomerAIModels.cs`; `CustomerAssistantTests.cs`. | FR-17/18; Figure 3.5; TC-A01 |
| PayPal seller commission settlement | `SellerFinanceController.cs`; `PayPalPaymentService.cs`; `Models/Database/FinancialRecords.cs`; commission-payment migration. | FR-12/23; UC-06 |
| Store report and accounting | `StoreReportsController.cs`; `Data/CommissionAccountingService.cs`; financial model classes; `StoreReportTests.cs`. | FR-11/23/27; TC-A35 |
| Theme and language preferences | `TagHelpers/ThemeHeadTagHelper.cs`; theme/language scripts and styles under `wwwroot/`. | FR-25; Section 3.5 |
| Security and rate limits | `Program.cs`; role attributes in controllers; payment/email/photo services; security-specific tests. | Section 3.7; Section 5 |
| Test outcomes | Command output captured in `docs/_work/test-results.txt`; methods in test project; project build command. | Table 5.1 / 5.2 |
| Git history and contributor evidence | `git log`; `git status`; `git remote -v`. | Section 6; Section 4.5 |
| Provider/deployment unknowns | No production host or workflow found in checked repository; only placeholder example settings and local launch profiles. | Sections 1.6, 4.4, 7.1; `DOCUMENTATION_GAPS.md` |
