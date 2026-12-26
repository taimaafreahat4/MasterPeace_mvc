<div align="center">
  <img src="docs/media/stockmind-logo-banner.png" alt="StockMind logo" width="440">
  <h1>StockMind</h1>
  <p><strong>Smarter inventory. Stronger business.</strong></p>
  <p>Marketplace and inventory planning for merchants, with practical AI support.</p>
</div>

[![.NET 10](https://img.shields.io/badge/.NET-10-512BD4?logo=dotnet&logoColor=white)](https://dotnet.microsoft.com/) ![ASP.NET Core MVC](https://img.shields.io/badge/ASP.NET_Core-MVC-512BD4) ![SQL Server](https://img.shields.io/badge/SQL_Server-Database-CC2927)

[![Watch the StockMind website walkthrough](docs/media/stockmind-home-tour.gif)](docs/media/stockmind-home-tour.mp4)

**Project files:** [Latest project documentation](docs/final-document-stockmind.docx) · [Presentation](docs/StockMind_Project_Presentation_English_Professional_Complete.pptx)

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

The login checks the submitted credentials on the server. Invalid details show an error and let the visitor retry or reset the password. Valid details open the workspace for that account's role.

```mermaid
flowchart LR
    Start([Open StockMind]) --> Login[Open the login page]
    Login --> Enter[Enter email and password]
    Enter --> Check[Server checks credentials]
    Check --> Valid{Credentials valid?}
    Valid -->|No| Failed[Show login error]
    Failed --> Retry{Try again or reset password?}
    Retry -->|Try again| Login
    Retry -->|Reset password| Reset[Request a secure reset link]
    Valid -->|Yes| Role{Account role}
    Role --> Buyer[Buyer workspace]
    Role --> Seller[Seller workspace]
    Role --> Admin[Admin console]
```

## User flow: buyer purchase and delivery

After signing in or registering as a buyer, the customer can browse offers, add products to the cart, pay at checkout, and follow the order until it arrives.

```mermaid
flowchart LR
    Visit([Visit StockMind]) --> Account{Have an account?}
    Account -->|No| Register[Register as a buyer]
    Account -->|Yes| SignIn[Sign in]
    Register --> Browse[Browse the marketplace]
    SignIn --> Browse
    Browse --> Product[Choose a product and quantity]
    Product --> Cart[Add it to the cart]
    Cart --> Review[Review cart and delivery details]
    Review --> Pay[Complete checkout and payment]
    Pay --> Paid{Payment successful?}
    Paid -->|No| Retry[Review details or retry payment]
    Retry --> Pay
    Paid -->|Yes| Confirmed[Order confirmed]
    Confirmed --> Prepare[Seller prepares the order]
    Prepare --> Shipped[Order is shipped]
    Shipped --> Delivered[Order is delivered]
    Delivered --> Received([Buyer receives the goods])
```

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

For database setup, provider configuration and deployment details, see [Customer AI setup](CUSTOMER_AI_SETUP.md) and the [project documentation](docs/final-document-stockmind.docx).

