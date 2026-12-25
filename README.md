# StockMind

### Smarter inventory. Stronger business.

[![.NET 10](https://img.shields.io/badge/.NET-10-512BD4?logo=dotnet&logoColor=white)](https://dotnet.microsoft.com/) ![ASP.NET Core MVC](https://img.shields.io/badge/ASP.NET_Core-MVC-512BD4) ![SQL Server](https://img.shields.io/badge/Database-SQL_Server-CC2927)

StockMind is a multi-vendor marketplace and inventory decision platform. Buyers discover products and track orders. Sellers manage listings, stock and sales, then use explainable analysis to evaluate a new purchase, forecast demand and find a way to sell surplus. Administrators oversee approvals and marketplace operations.

![StockMind home page](docs/media/home.png)

## The problem and the solution

Small merchants make connected decisions with scattered information: a supplier quote may hide the full cost of an order; sales history may not make future demand obvious; and slow-moving stock may sit without a clear next step. StockMind brings those records and workflows together so a seller can review the evidence before acting.

| Merchant question | StockMind workflow |
| --- | --- |
| **Should I buy this new product?** | Enter the product, supplier quote, selling price, costs, timing and demand evidence. Review landed cost, margin, recovery units and an explained recommendation. The new-product decision does not use the quantity already in the seller's store. |
| **How much might I sell?** | Forecast demand from recorded delivered sales for a selected location and 7, 30, 60 or 90 day period, alongside available stock and stated assumptions. |
| **What should I do with surplus?** | Review pricing and demand signals, consider discounts or complementary products, and confirm a bundle for publication. |
| **How do customers find the right offer?** | Browse the marketplace or ask the catalog-aware assistant in natural language, including product and image-based questions. |

Recommendations support the merchant's decision. Calculated figures and their inputs remain visible, and a forecast depends on the quality of recorded sales.

## Explore the project

- [**Project presentation**](docs/StockMind_Project_Presentation_English_Professional_Complete.pptx) — a 10-slide English overview of the merchant problem, the solution and the main AI ideas.
- [**Project documentation**](docs/StockMind_Project_Documentation_Condensed.docx) — the condensed graduation project report with requirements, architecture and workflows.
- [**Customer AI setup**](CUSTOMER_AI_SETUP.md) — assistant capabilities and provider configuration.
- [**Catalog photography notes**](docs/catalog-photography.md) — image provenance and the catalog photo refresh process.

## Main capabilities

### For buyers

- Search and filter approved marketplace offers, including bundles.
- Use a cart and checkout, then view orders, delivery progress and invoices.
- Ask the AI assistant about real catalog items and navigate to relevant offers.

### For sellers

- Manage a storefront, product photos, listings, branch inventory, incoming orders and sales.
- Evaluate a proposed purchase using product and quote details, with costs, margin and a reasoned recommendation.
- Forecast demand from delivered sales and compare it with available inventory.
- Review surplus recommendations, pair complementary products and confirm bundle offers.
- Review monthly earnings, marketplace commission, statements and settlements.
- Optionally improve a product photo's background and lighting before using it in an analysis.

### For administrators

- Review seller and product approvals, orders and delivery activity.
- Monitor marketplace reports, finance records and support conversations.

## Screenshots

| Marketplace | Seller AI tools |
| --- | --- |
| <img src="docs/media/marketplace.png" alt="StockMind marketplace and categories" width="500"> | <img src="docs/media/seller_tools.png" alt="Purchase analysis, recommendations and demand forecast tools" width="500"> |
| Bundle review | AI assistant |
| <img src="docs/media/bundle_review.png" alt="Seller reviewing the products and price in a bundle" width="500"> | <img src="docs/media/chatbot.png" alt="StockMind assistant answering a user question" width="500"> |

The seller cards are an overview of available tools. Purchase analysis uses the proposed product's quote and demand evidence; existing store stock does not decide whether to buy. The forecast compares available stock with its sales estimate separately.

## How a decision becomes an action

![Animated StockMind seller workflows: purchase decision and demand forecast](docs/media/stockmind_seller_ai_workflow.gif)

Core commerce rules, stock reservations and payment verification run on the server. AI assists with explanation, discovery and suggestions; it does not replace those checks.

## System diagrams

### Architecture

```mermaid
flowchart LR
    Buyer[Buyer] --> MVC[ASP.NET Core MVC]
    Seller[Seller] --> MVC
    Admin[Administrator] --> MVC
    MVC --> Services[Business services]
    Services --> DB[(SQL Server)]
    Services --> AI[Configured AI providers]
    Services --> Payments[Payment and email providers]
```

### Seller purchase analysis and forecast

```mermaid
flowchart LR
    subgraph Purchase["New-product purchase decision"]
        Quote["Supplier quote, quantity, selling price"] --> Economics["Landed cost, profit and margin"]
        Evidence["Comparable sales, equivalent-product sales, traffic, or confirmed demand"] --> Policy["Deterministic purchase policy"]
        Economics --> Policy
        Timing["Lead time, season, shelf life"] --> Policy
        Budget["Optional budget"] --> Policy
        Policy --> Verdict["Buy · buy a smaller trial · wait · do not buy"]
        Policy -. "calculated reason only" .-> Gemini["Optional Gemini wording"]
    end
    subgraph Forecast["Demand forecast"]
        Sales["Delivered-order history"] --> Math["Backtested statistical forecast"]
        Factors["Supported trend, weekday, seasonality and stock-out factors"] --> Math
        Math --> Plan["7 / 30 / 60 / 90 days and 12 monthly totals"]
        Math -. "optional PDF narrative" .-> Qwen["Local Qwen through Ollama"]
    end
    Stock["Current store stock"] -. "separate comparison only" .-> Coverage["Forecast stock coverage"]
```

Purchase analysis is driven by the proposed product's quote, entered demand evidence, and selling constraints. Existing store, branch, category, and equivalent-product stock quantities do not enter the recommendation. Gemini only paraphrases the rule engine's reason; it cannot change the decision, suggested quantity, or financial figures.

The forecast calculates expected sales from delivered history. The page compares current free stock separately; changing that quantity does not change expected demand. It uses up to 365 days of local history and needs at least 28 days of history plus 10 delivered units in the last 90 days for a product-specific estimate. It reports whole-unit demand for 7, 30, 60, and 90 days and for each of the next 12 full calendar months. Trend, weekday, and monthly seasonality are applied only when the recorded data supports them. Stock-out adjustment requires complete historical availability. Holidays and promotions are not applied without verified event history. Local Qwen can add qualitative context to the downloadable forecast PDF; the application-generated forecast values stay authoritative.

## Technology and project structure

| Layer | Technologies and responsibility |
| --- | --- |
| Web application | .NET 10, ASP.NET Core MVC, Razor, HTML, CSS and JavaScript |
| Data | Entity Framework Core 10 and SQL Server |
| AI | Configured customer AI providers; optional local Ollama for seller analysis; local ONNX background removal for product photos |
| Operations | Role-based access, server-side validation, order and inventory records, reports and PDF output |

```text
Controllers/      MVC routes and workflows
Services/         Business rules, AI integrations and reports
Data/             EF Core context and data services
Models/           Entities and view models
Views/            Razor pages and shared components
wwwroot/          Public styles, scripts and assets
Database/         SQL setup and restore scripts
docs/             Project files and README screenshots
```

## Requirements

- .NET 10 SDK and a SQL Server instance for the database-backed application.
- `sqlcmd` when restoring a backup or applying the SQL setup scripts.
- Optional AI, email and payment providers require their own configuration and credentials.


## Getting started

Clone the repository and restore/build the project:

```powershell
git clone https://github.com/taimaafreahat4/MasterPeace_mvc.git
cd MasterPeace_mvc
dotnet --info
dotnet restore .\StockMind.csproj
dotnet build .\StockMind.csproj
```

### Preview the interface without a database

The preview profile serves the static interface at `http://localhost:5297`. It is intended for visual review; it does not persist marketplace or administration actions to a database.

```powershell
dotnet run --project .\StockMind.csproj --launch-profile "Preview (no database)"
```

Alternatively, run `Open StockMind Preview.cmd` from File Explorer.

### Run the database-backed MVC application

Set the local connection string with .NET User Secrets. Do not commit database credentials or private connection settings to Git:

```powershell
dotnet user-secrets set "ConnectionStrings:StockMind" "Server=localhost;Database=StockMindMVC;Integrated Security=True;Encrypt=True;TrustServerCertificate=True"
```

After completing the [database setup](#database-setup), start MVC with preview mode disabled:

```powershell
dotnet run --project .\StockMind.csproj --no-launch-profile -- --urls http://localhost:5299 --SitePreview=false
```

Open `http://localhost:5299`. Update the server, database, and authentication settings for your environment. The example uses Windows Authentication for a local SQL Server instance; production deployments should use an appropriately scoped database identity and secure connection settings.

> `appsettings.json`, `appsettings.Development.json`, and developer-specific project settings are local configuration files and are excluded from Git. Use User Secrets for local development and a protected environment variable or secret manager for deployment.

### Password reset email configuration

The Forgot password flow sends single-use reset links through SMTP. Configure one sender account with User Secrets for local development or a protected environment variable/secret manager for deployment; the account does not need administrator access to request a password reset. Existing saved mail settings remain a fallback for older installations.

For local development, set these User Secrets on the Stock Mind project:

```powershell
dotnet user-secrets set "Smtp:Host" "smtp.gmail.com" --project .\StockMind.csproj
dotnet user-secrets set "Smtp:Port" "587" --project .\StockMind.csproj
dotnet user-secrets set "Smtp:EnableSsl" "true" --project .\StockMind.csproj
dotnet user-secrets set "Smtp:Username" "sender@gmail.com" --project .\StockMind.csproj
dotnet user-secrets set "Smtp:Password" "GOOGLE_APP_PASSWORD" --project .\StockMind.csproj
dotnet user-secrets set "Smtp:From" "sender@gmail.com" --project .\StockMind.csproj
```

Replace `GOOGLE_APP_PASSWORD` in the terminal with the sender account's App Password. Never paste it into chat or commit it. In deployed environments, the corresponding keys are:

- `Smtp__Host`
- `Smtp__Port` (commonly `587`)
- `Smtp__Username`
- `Smtp__Password` (use a provider app password; never commit it)
- `Smtp__From`
- `Smtp__EnableSsl` (`true`)

Set `PasswordRecovery__PublicOrigin` to the site's HTTPS origin, such as `https://stock.example.com`, so recipients can open the links from their email. Production requires this explicit HTTPS origin; the app does not trust a request `Host` header. The standard local Development profiles use fixed loopback origins (`http://localhost:5299` and `https://localhost:7186`); configure the origin explicitly if you use another port. Open local links on the same computer as the running app.

Reset links expire after 30 minutes, previous unused links are invalidated when a new one is issued, and only a SHA-256 digest is stored in the database. The public response is the same for registered and unregistered addresses. When SMTP is unavailable, the server logs the delivery/configuration reason and never prints the reset link or token.

Run `dotnet run --project .\StockMind.csproj --launch-profile "Database (SQL Server)" -- check-email` to verify SMTP connection/authentication without sending mail. Run the same command with `send-test-email` to send a separate test message to the configured sender address; it contains no reset link or token.

The isolated flow tests use a new LocalDB database per run:

```powershell
dotnet test .\Tests\StockMind.PasswordRecovery.Tests\StockMind.PasswordRecovery.Tests.csproj
```

### Sign in with Google

1. The local Visual Studio **Database (SQL Server)** profile prepares the Google account table on startup. For other profiles and deployments, apply the `AddGoogleAccountLinks` migration or run `Database/10-google-accounts.sql` against the database used by MVC.
2. Create a **Web application** OAuth client in the project's Google Cloud configuration. Register `http://localhost:5299/signin-google` for the local database profile, and the matching HTTPS callback for your deployed site. Add the intended Google accounts as test users while the consent screen is in testing.
3. In Visual Studio, use **Manage User Secrets** for the Stock Mind project and set `Authentication:Google:ClientId` and `Authentication:Google:ClientSecret`. Use `Authentication__Google__ClientId` and `Authentication__Google__ClientSecret` in deployed environment variables. Restart the application after configuration.

The user chooses Buyer or Seller after Google verification. Stock Mind uses Google's stable account ID for returning users. The first link or sign-up requires a verified Gmail or Google Workspace address. Seller sign-up follows the existing approval flow. Google verification on the recovery page can reset the local password of a matching Buyer or Seller account. Standard reset emails use the separate SMTP configuration above.

## Database setup
### Restore the project database

The repository does not include a `.bak` file. Provide an authorized backup file that SQL Server can read. The restore script creates a new database named `StockMindMVC`, then applies setup scripts `01` through `08` in order. It requires `sqlcmd` and sufficient SQL Server permissions.

```powershell
.\Database\Restore-StockMind.ps1 -BackupPath 'C:\path\to\StockMindDB.bak'
```

To target a named SQL Server instance:

```powershell
.\Database\Restore-StockMind.ps1 -BackupPath 'C:\path\to\StockMindDB.bak' -Server 'localhost\SQLEXPRESS'
```

### Update an existing database

For a database restored outside the script, review and apply the relevant SQL files in `Database/` for that database version. The restore script applies these setup scripts automatically when restoring a new database from the supported backup.

The additive schema for revenue statements, marketplace commission entries, settlement records, and seller messaging is separate. Apply it after the core database and seller profile tables are available:

```powershell
sqlcmd -S localhost -E -C -b -d StockMindMVC -i .\docs\proposals\2026-12-revenue-messaging-schema.sql
```

Confirm the server and database name before running the command. The script adds schema objects; apply it only to the intended Stock Mind database.

### Data model

`StockMindDb` maps the platform's users and roles, seller stores, products, inventory, carts, favorites, orders and order items, shipments, payments, subscriptions, commission ledger, monthly statements, settlement records, and communications. EF Core migrations and a model snapshot are included in `Migrations/`. SQL scripts in `Database/` support setup of existing restored databases.

## Administrator account

Public registration is for buyer and seller accounts. Provision an administrator from a trusted development or operations environment connected to the database. Supply a new password locally; never store credentials in this README or in the repository.

```powershell
$securePassword = Read-Host 'New administrator password' -AsSecureString
$env:STOCKMIND_PROVISION_PASSWORD = [System.Net.NetworkCredential]::new('', $securePassword).Password
dotnet run --project .\StockMind.csproj --no-launch-profile -- provision admin admin@your-domain.example 'Stock Mind Admin'
Remove-Item Env:\STOCKMIND_PROVISION_PASSWORD
```

To reset the password for an existing account while preserving its database role:

```powershell
$securePassword = Read-Host 'New account password' -AsSecureString
$env:STOCKMIND_PROVISION_PASSWORD = [System.Net.NetworkCredential]::new('', $securePassword).Password
dotnet run --project .\StockMind.csproj --no-launch-profile -- reset-password existing-account@example.com
Remove-Item Env:\STOCKMIND_PROVISION_PASSWORD
```

Replace the example email addresses with addresses you control. Clear the temporary environment variable when the command completes. Do not share administrator credentials or commit them to the repository.

## Application routes

| Route | Page |
| --- | --- |
| `/` | Home page |
| `/Market` | Marketplace and product categories |
| `/Account/Login` | Sign in |
| `/Account/Register` | Buyer or seller registration |
| `/Cart` | Shopping cart |
| `/Orders` | Orders and order details |
| `/Buyer` | Buyer dashboard |
| `/Seller` | Seller dashboard |
| `/Seller/Plans` | Seller subscriptions |
| `/SellerFinance` | Seller financial statements |
| `/SellerCommunication` | Seller messages to administration |
| `/Admin` | Administration workspace |
| `/StoreReports` | Administration revenue reports |
| `/AdminCommunication` | Administration message inbox |

Protected routes may require authentication and a specific role.

## Security and deployment notes

- Keep local settings, passwords, database backups, and private connection strings out of Git.
- Store connection strings in User Secrets locally and in a protected secret manager or environment variables in deployed environments.
- Use HTTPS and a least-privilege SQL Server identity in production.
- Verify the target database and retain a backup before applying schema changes to an existing environment.
- Online payment and subscription flows require configured provider credentials and should be verified in the target environment.
- Analysis tools provide estimates based on entered data and recorded activity; they do not guarantee sales or use a live external market-data feed.

## Repository

GitHub: [taimaafreahat4/MasterPeace_mvc](https://github.com/taimaafreahat4/MasterPeace_mvc) · default branch: `main`.

## Product photos and Arabic interface

Before You Buy requires a JPG, PNG, or WEBP product photo up to 1.5 MB. This is checked on the server as well as in the form. The upload is immediately below the selling-price inputs.

The enhancement preview first uses Gemini 3.1 Flash Lite to frame the named product when automatic framing is selected and `CustomerAI:Gemini:ApiKey` is configured in User Secrets or environment settings. The photo is sent to the configured Google AI service for this optional step. Manual framing (drag selection or percentage inputs) works without that key. Background removal uses U2Net locally through ONNX Runtime, followed by a white or transparent studio canvas and optional gentle lighting adjustment. It preserves existing product pixels rather than generating a replacement product. The first run downloads the fixed, SHA-256-verified U2Net model (approximately 176 MB) into ignored `App_Data/ai-models/`; the app needs outbound HTTPS and write access there for initial setup. Subsequent background removal works locally.

Enhancement requires an authenticated seller, an antiforgery token, and the product-photo rate limit. Images larger than 20 megapixels or animated images are rejected. Photos are only attached to the normal analysis when the seller chooses the preview or original and submits the form. An uncertain or unavailable automatic framing result falls back to a clearly labelled manual selection workflow.

Arabic is applied through the shared language controller, including purchase-report explanations, live monetary amounts, inline chart labels, validation messages and RTL layout. The selected language also reaches seller AI requests through a language preference cookie, so new generated explanations use Arabic. Product names and submitted numeric/enum values remain unchanged.

Relevant checks:

```powershell
node Tests/Frontend/language.test.cjs
dotnet test Tests/StockMind.PasswordRecovery.Tests/StockMind.PasswordRecovery.Tests.csproj --filter FullyQualifiedName~ProductPhotoFocusTests
```
