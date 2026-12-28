<div align="center">
  <img src="docs/media/stockmind-logo-banner.png" alt="StockMind logo" width="440">
  <h1>StockMind</h1>
  <p><strong>Smarter inventory. Stronger business.</strong></p>
  <p>Marketplace and inventory planning for merchants, with practical AI support.</p>
</div>

[![.NET 10](https://img.shields.io/badge/.NET-10-512BD4?logo=dotnet&logoColor=white)](https://dotnet.microsoft.com/) ![ASP.NET Core MVC](https://img.shields.io/badge/ASP.NET_Core-MVC-512BD4) ![SQL Server](https://img.shields.io/badge/SQL_Server-Database-CC2927)

[![Watch the StockMind website walkthrough](docs/media/stockmind-home-tour.gif)](docs/media/stockmind-home-tour.mp4)

**Project files:** [Latest project documentation ](https://drive.google.com/file/d/1QURynp1mTAXXwsxLn7p62yvVb3XyfeLI/view?usp=sharing) · [Presentation]([docs/StockMind_Project_Presentation_English_Professional_Complete.pptx](https://docs.google.com/presentation/d/1-i0OIrpGsLRtA-W8-7e1Ne00lsnxmnKx/edit?usp=sharing&ouid=115245044967635713667&rtpof=true&sd=true))

## What StockMind does

StockMind connects a multi-seller marketplace with tools for buying, inventory and sales planning.

| Need | Tool |
| --- | --- |
| Decide whether to buy a new product | Purchase analysis calculates costs and margin, reviews demand evidence, and explains a rule-based decision. Current store stock does not decide the result. |
| Plan expected sales | Demand forecast uses delivered sales history. Inventory coverage is shown separately from the forecast. |
| Move surplus products | Seller tools suggest pricing actions and complementary bundles. |
| Find marketplace products | Search, filters and a catalog-aware assistant help buyers explore offers. |

## Main features

- **Buyers:** marketplace, cart, checkout, orders, delivery tracking and invoices.
- **Sellers:** storefront, product photos, branch stock, sales, purchase analysis, demand forecast, bundles and financial statements.
- **Administrators:** seller and product approvals, order oversight, reports and support conversations.
- **AI:** Gemini can phrase the purchase rule's explanation; it cannot change the result or calculated values. Optional local Qwen can add context to forecast PDFs. Forecast numbers come from recorded sales and supported statistical factors.

## Screenshots

| Marketplace | Seller AI tools |
| --- | --- |
| <img src="docs/media/marketplace.png" alt="StockMind marketplace" width="520"> | <img src="docs/media/seller_tools.png" alt="Seller purchase and forecast tools" width="520"> |

| Bundle review | AI assistant |
| --- | --- |
| <img src="docs/media/bundle_review.png" alt="Seller bundle review" width="520"> | <img src="docs/media/chatbot.png" alt="StockMind AI assistant" width="520"> |

## User flow: website login

The animated flow shows how StockMind checks a sign-in and routes each account to its workspace.

![Animated StockMind login flow](docs/media/login-user-flow.gif)

<details>
<summary>What happens when sign-in fails?</summary>

StockMind shows an error and lets the visitor retry or request a password-reset link.
</details>

<details>
<summary>What happens after sign-in succeeds?</summary>

StockMind opens the workspace that matches the account role: buyer, seller, or administrator.
</details>

## User flow: buyer purchase and delivery

The buyer journey is animated below. Click each item to see what happens at that stage.

![Animated buyer purchase and delivery flow](docs/media/buyer-purchase-flow.gif)

<details>
<summary>1. Sign in and browse the marketplace</summary>

Create a buyer account or sign in, then browse marketplace offers.
</details>

<details>
<summary>2. Choose products and review the cart</summary>

Open a product, select the quantity, add it to the cart, and review the order and delivery details.
</details>

<details>
<summary>3. Pay and follow delivery</summary>

Complete checkout. If payment fails, review the details and retry. After payment succeeds, the seller prepares and ships the order; the buyer can follow its progress until delivery.
</details>

## How seller decisions work

![Animated purchase and demand forecast workflows](docs/media/stockmind_seller_ai_workflow.gif)

```mermaid
flowchart LR
    Quote[Supplier quote and quantity] --> Costs[Landed cost, profit and margin]
    Evidence[Demand evidence and timing] --> Rules[Purchase decision rules]
    Costs --> Rules
    Budget[Optional budget] --> Rules
    Rules --> Verdict[Buy · smaller trial · wait · do not buy]
    Rules -. optional wording .-> Gemini[Gemini]

    Sales[Delivered sales history] --> Forecast[Statistical demand forecast]
    Factors[Supported trend, weekdays and seasonality] --> Forecast
    Forecast --> Periods[7 · 30 · 60 · 90 days and 12 monthly totals]
    Stock[Available stock] -. separate comparison .-> Coverage[Stock coverage]
```

Purchase decisions use the proposed product's quote, entered demand evidence and selling constraints. Existing store, branch and category stock are excluded. Forecast demand is calculated from recorded delivered orders; stock only affects the separate coverage comparison. Trend, weekday, seasonality and stock-out adjustments apply only when the history supports them.

## Technology

- .NET 10, ASP.NET Core MVC, Razor, HTML, CSS and JavaScript
- Entity Framework Core 10 and SQL Server
- Configurable AI providers, optional local Ollama, and ONNX image processing
- Server-side authorization, validation, order, inventory and payment checks

```mermaid
flowchart LR
    Browser[Buyer, seller and admin] --> Web[ASP.NET Core MVC]
    Web --> Services[Application services]
    Services --> Data[(SQL Server)]
    Services --> AI[Configured AI providers]
    Services --> Integrations[Payment and email providers]
```

## Run locally

Requirements: .NET 10 SDK and SQL Server. Configure a local connection string with User Secrets; keep credentials out of Git.

```powershell
git clone https://github.com/taimaafreahat4/MasterPeace_mvc.git
cd MasterPeace_mvc
dotnet restore .\StockMind.csproj
dotnet build .\StockMind.csproj
```

To preview the interface without a database:

```powershell
dotnet run --project .\StockMind.csproj --launch-profile "Preview (no database)"
```

