# Stock Mind

### Multi-vendor marketplace and revenue management platform

[![.NET 10](https://img.shields.io/badge/.NET-10.0-512BD4?logo=dotnet&logoColor=white)](https://dotnet.microsoft.com/)
[![ASP.NET Core MVC](https://img.shields.io/badge/ASP.NET_Core-MVC-512BD4)](https://learn.microsoft.com/aspnet/core/)
[![SQL Server](https://img.shields.io/badge/Database-SQL_Server-CC2927?logo=microsoftsqlserver&logoColor=white)](https://www.microsoft.com/sql-server)

Stock Mind is a multi-vendor commerce platform for browsing and purchasing products, managing seller storefronts, reviewing listings, tracking orders, and monitoring marketplace revenue. The application combines an ASP.NET Core MVC experience with a SQL Server-backed commerce and accounting system.

## Contents

- [Platform overview](#platform-overview)
- [Features](#features)
- [Roles and access](#roles-and-access)
- [Technology stack](#technology-stack)
- [Project structure](#project-structure)
- [Requirements](#requirements)
- [Getting started](#getting-started)
- [Database setup](#database-setup)
- [Administrator account](#administrator-account)
- [Application routes](#application-routes)
- [Security and deployment notes](#security-and-deployment-notes)

## Platform overview

Stock Mind supports three core workflows:

1. **Buyers** discover approved products, manage a multi-item cart, place orders, and follow delivery updates.
2. **Sellers** manage their stores, inventory, listings, orders, analysis tools, subscriptions, and financial statements.
3. **Administrators** review stores and products, manage platform activity, oversee revenue, and communicate with sellers.

Operational data—including accounts, products, inventory, carts, orders, shipments, payments, subscriptions, messages, commissions, and statements—is stored in SQL Server. MVC pages are rendered with Razor. A separate static preview mode is available for reviewing the interface without connecting to a database.

## Features

### Marketplace and checkout

- Browse products by category, search listings, apply filters, sort results, and view product details.
- Display approved and active listings in the marketplace. Newly submitted products remain pending until approved by an administrator.
- Add multiple products to the cart, adjust quantities, remove items, and review totals before checkout.
- Save order items and their prices, delivery details, payment records, and shipment status.
- Track order progress and submit feedback after delivery.
- Maintain a buyer dashboard and favorites list.

### Seller workspace

- Create a storefront and manage store details, product listings, photos, prices, and quantities.
- Submit products for review; listings become visible in the marketplace only after administrative approval.
- Manage inventory, surplus listings, incoming orders, and sales activity.
- Use purchase evaluation and surplus recommendation tools based on store inputs and internal analysis rules.
- Review subscription plans and payment status for seller tools.
- View monthly statements with product sales, marketplace commission, seller earnings, and settlements.
- Exchange support and account messages with administrators.

### Administration and revenue reporting

- Manage user accounts and seller stores.
- Review and approve stores and product listings before publication.
- Review orders, delivery progress, and payment records.
- Filter reports by date range and order status, and export report data as CSV.
- Review commission ledger entries, monthly seller statements, settlements, and adjustments.
- Report marketplace sales and seller subscription revenue.
- Manage support messages and seller communications.

Marketplace commission is calculated on the server and recorded in the accounting ledger. Orders currently use cash on delivery. Seller subscription payments follow a manual review workflow; this repository does not include a production card-payment provider.

## Roles and access

| Role | Primary access |
| --- | --- |
| Visitor | Public pages, categories, and approved marketplace listings |
| Buyer | Cart, checkout, orders, profile, and feedback |
| Seller | Store workspace, listings, inventory, orders, analysis tools, subscriptions, finance, and seller communications |
| Administrator | User and store management, product approvals, orders, reports, and communications |

Authorization is enforced on the server for protected requests. Visitors can browse the marketplace, while confirming a purchase requires an account. Submitting a product does not publish it; the listing must pass administrative review first.

## Technology stack

- **.NET 10** and **ASP.NET Core MVC** for application hosting and request handling.
- **Razor Views** for server-rendered application pages.
- **Entity Framework Core 10** with the **SQL Server** provider for database access.
- **HTML, CSS, and JavaScript** for marketplace, seller, and administration interfaces.
- Cookie authentication with role and account state checked against the database.

## Project structure

```text
Controllers/       MVC controllers and marketplace, seller, and admin workflows
Data/              EF Core context, accounting services, and maintenance jobs
Models/            View models, forms, and database entities
Migrations/        EF Core migrations and model snapshot
Views/             Razor pages and shared layouts/components
wwwroot/           Application CSS, JavaScript, and public assets
PreviewAssets/     Static interface preview pages and their assets
Database/          SQL setup scripts and database restore utility
docs/proposals/    Additive revenue and messaging schema script
```

## Requirements

- .NET 10 SDK.
- SQL Server with permission to access and update the application database.
- `sqlcmd` for restoring a database backup or applying SQL setup scripts.
- Visual Studio 2022 with .NET 10 support is optional for IDE-based development.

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
- Payment and subscription flows are manual or development-oriented; no production payment gateway is configured here.
- Analysis tools provide estimates based on application data and internal rules. They do not connect to a live external market-data service.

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
