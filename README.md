<div align="center">
  <img src="docs/media/stockmind-logo-banner.png" alt="StockMind" width="420">
  <h1>StockMind</h1>
  <p><strong>Smarter inventory. Stronger business.</strong></p>
  <p>A marketplace connecting buyers and sellers, with decision support for purchasing and inventory planning.</p>
  <p><a href="#product-tour">Product tour</a> · <a href="#features">Features</a> · <a href="#run-locally">Run locally</a> · <a href="#documentation">Documentation</a></p>
</div>

![.NET 10](https://img.shields.io/badge/.NET-10-512BD4?logo=dotnet&logoColor=white)
![ASP.NET Core MVC](https://img.shields.io/badge/ASP.NET_Core-MVC-512BD4)
![SQL Server](https://img.shields.io/badge/SQL_Server-EF_Core_10-CC2927)
![Languages](https://img.shields.io/badge/Interface-Arabic_%26_English-7C3AED)

[![Watch the StockMind website walkthrough](docs/media/readme-home.png)](docs/media/stockmind-home-tour.mp4)

[▶ Watch the website walkthrough](docs/media/stockmind-home-tour.mp4)

## Overview

StockMind brings the buying, selling and inventory cycle into one platform. Buyers discover products and track purchases. Sellers manage their catalog and branches, assess supplier quotes, forecast demand and review stock recommendations. Administrators handle approvals, orders, activity notifications, reports and seller payouts.

The interface supports Arabic and English, RTL and LTR layouts, light and dark themes, and responsive page layouts.

## Product tour

<table>
  <tr>
    <td width="50%"><strong>Browse categories</strong><br><img src="docs/media/readme-categories.png" alt="Marketplace category grid" width="520"></td>
    <td width="50%"><strong>Seller AI tools</strong><br><img src="docs/media/readme-seller-tools.png" alt="Purchase analysis, recommendations and demand forecast entry points" width="520"></td>
  </tr>
  <tr>
    <td><strong>Evaluate a supplier quote</strong><br><img src="docs/media/readme-purchase-analysis.png" alt="New product quote form with cost preview" width="520"></td>
    <td><strong>Administrator workspace</strong><br><img src="docs/media/readme-admin-overview.png" alt="Administrator overview with financial summary and review queues" width="520"></td>
  </tr>
  <tr>
    <td><strong>Track delivery</strong><br><img src="docs/media/readme-order-tracking.png" alt="Order shipment progress and delivery details" width="520"></td>
    <td><strong>Ask StockMind AI</strong><br><img src="docs/media/readme-ai-assistant.png" alt="StockMind assistant answering a question in Arabic" width="240"></td>
  </tr>
</table>

Screenshots are taken from the project documentation. Available actions depend on the account role and configured services.

## Features

| Workspace | Main capabilities |
| --- | --- |
| **Buyer** | Browse and search offers, manage cart and favorites, use configured PayPal or cash-on-delivery checkout, track orders, confirm receipt, access invoices and submit feedback. |
| **Seller** | Complete business verification, manage listings and product photos, maintain branch stock, review sales, analyze supplier quotes, forecast demand, publish bundles, confirm branch transfers and access financial records. |
| **Administrator** | Review seller applications, moderate products and feedback, manage orders and delivery evidence, receive activity notifications, download seller reports as PDF and review seller payouts. |
| **Shared services** | Role-based accounts, password recovery, existing-account Google sign-in on Login, notifications and a catalog-grounded AI assistant with text and photo search. |

### Seller decision support

| Tool | What it uses | What it produces |
| --- | --- | --- |
| **Purchase analysis** | Proposed product, supplier quote, quantity, selling costs, demand evidence and an optional budget. | Landed cost, profit, margin and a decision such as buy, buy a smaller trial, wait or do not buy. Existing store stock does not determine this decision. |
| **Demand forecast** | Recorded delivered sales for the selected product and optional branch. Limited history may use a clearly labeled similar-category estimate. | Estimates for 7, 30, 60 and 90 days, a monthly plan, and a separate stock-coverage comparison. |
| **AI recommendations** | Available products, complementary pairs, stock and branch locations. | Bundles with a reason, quantity and price, or a proposed transfer between branches. Stock is reserved or moved only after seller confirmation. |

### Catalog-aware assistance

The customer assistant searches available marketplace offers using Arabic or English descriptions and uploaded photos. Product type, color and material help rank alternatives. Provider failures and a genuine lack of matching offers are handled separately; visual matches and forecasts remain estimates.

### Payments and seller payouts

- Buyer checkout supports configured PayPal payments and cash on delivery.
- Administrators review eligible closed monthly statements: **70% seller share, 30% platform commission**. AI subscriptions are separate platform income.
- Seller transfers use the **PayPal Payouts API** with recipient, amount and provider-status checks. A transfer is recorded as paid only after a verified `SUCCESS` result.
- **Daily test** is a separate Sandbox workflow. It does not send real money or settle a Live monthly statement.

Payouts require the merchant's PayPal Payouts access, server credentials and eligible recipient records. See [seller payout setup and reconciliation](docs/seller-payouts.md).

## Architecture

```mermaid
flowchart LR
    Users[Buyer / Seller / Administrator] --> MVC[ASP.NET Core MVC and Razor]
    MVC --> Services[Application services]
    Services --> EF[Entity Framework Core]
    EF --> DB[(SQL Server)]
    Services --> AI[Configured AI providers]
    Services --> PayPal[PayPal checkout and payouts]
    Services --> Identity[Google sign-in and SMTP email]
    Services --> PDF[PDF reports and receipts]
```

| Layer | Technology |
| --- | --- |
| Web application | .NET 10, ASP.NET Core MVC, Razor, HTML, CSS and JavaScript |
| Persistence | Entity Framework Core 10 and SQL Server |
| AI | Configurable Gemini, NVIDIA Nemotron and local Ollama adapters; ONNX image processing |
| Reports and media | QuestPDF, QRCoder and SkiaSharp |
| Integrations | PayPal, Google OAuth and SMTP through MailKit |

Gemini supports configured customer chat/vision and optional purchase explanations. Nemotron is an alternative customer provider; seller recommendations use local Ollama. AI wording cannot override server-calculated purchase decisions or financial amounts. Provider credentials and local models are configured separately.

## Run locally

### Requirements

- .NET 10 SDK
- SQL Server for the persistent application
- Node.js to run the JavaScript regression checks
- Credentials or local models for the optional integrations you want to use

### 1. Get the project

```powershell
git clone https://github.com/taimaafreahat4/MasterPeace_mvc.git
cd MasterPeace_mvc
dotnet restore .\StockMind.csproj
dotnet build .\StockMind.csproj
```

### 2. Configure the database

Use a prepared StockMind SQL Server database. The **Database (SQL Server)** launch profile currently targets `localhost` / `StockMindDB` with Windows authentication. If your server or database differs, update that profile's `ConnectionStrings__StockMind` value in [launchSettings.json](Properties/launchSettings.json).

The [Database folder](Database) contains preparation scripts and `Restore-StockMind.ps1`, which requires a separately supplied backup and restores it as `StockMindMVC`. If you use that restore script, point the connection at the restored database name. The restore script and EF migrations serve different setup steps; review the existing database and pending migrations before applying changes.

### 3. Start the application

```powershell
dotnet run --project .\StockMind.csproj --launch-profile "Database (SQL Server)"
```

Open **http://localhost:5299**. In Visual Studio, open `StockMind.sln` and select the same launch profile.

For a separate interface preview without a database:

```powershell
dotnet run --project .\StockMind.csproj --launch-profile "Preview (no database)"
```

That profile opens **http://localhost:5297** and does not run persistent account, order or payment workflows. The `http` profile is also a preview profile, on port `5090`.

### 4. Enable optional services

Keep credentials in .NET User Secrets or deployment environment variables. [appsettings.Local.example.json](appsettings.Local.example.json) shows placeholder values; [customer AI setup](CUSTOMER_AI_SETUP.md) and [seller payout setup](docs/seller-payouts.md) cover their service requirements.

| Service | Configuration section |
| --- | --- |
| Google sign-in | `Authentication:Google` |
| Password recovery and delivery email | `Smtp`, `PasswordRecovery` |
| Buyer payments and seller transfers | `PayPal` |
| Customer chat and visual search | `CustomerAI` |
| Local seller recommendations | `Ollama` |
| Purchase rules and forecasts | `PurchaseDecision`, `DemandForecast` |

Never commit passwords, API keys, database backups or real payment credentials. Configure Sandbox accounts for payment demonstrations.

## Verification

Run the relevant checks from the repository root:

```powershell
dotnet test .\Tests\StockMind.PasswordRecovery.Tests\StockMind.PasswordRecovery.Tests.csproj
dotnet test .\Tests\StockMind.SellerVerification.Tests\StockMind.SellerVerification.Tests.csproj
node --test .\Tests\UI\admin-notifications.test.cjs .\Tests\UI\language.test.cjs .\Tests\UI\theme.test.cjs
```

Coverage includes account recovery, seller verification, notifications, visual catalog matching, payment adapters and language/theme behavior. Some integration checks require SQL Server and local environment setup. Adapter tests use controlled responses and do not establish a successful Live payment or guaranteed model accuracy.

## Project structure

```text
Controllers/       HTTP endpoints and role-based workflows
Services/          Commerce, inventory, AI, payments and reporting
Data/              EF Core database context and persistence helpers
Models/            Database entities and view models
Views/             Razor pages and shared components
wwwroot/           Public styles, scripts and image assets
PreviewAssets/     Assets for the standalone interface preview
Database/          Database preparation and restore scripts
Migrations/        EF Core schema migrations
Tests/             .NET and JavaScript regression checks
docs/              Project documentation and screenshots
```

## Documentation

- [Updated project documentation — Google Drive](https://docs.google.com/document/d/1QURynp1mTAXXwsxLn7p62yvVb3XyfeLI/edit)
- [Project presentation — Google Slides](https://docs.google.com/presentation/d/1-i0OIrpGsLRtA-W8-7e1Ne00lsnxmnKx/edit)
- [Customer AI configuration](CUSTOMER_AI_SETUP.md)
- [Seller payouts and reconciliation](docs/seller-payouts.md)

**Developed by Taimaa Mohammad Jrouh Freahat · Orange Coding Academy, Irbid · Graduation project**
