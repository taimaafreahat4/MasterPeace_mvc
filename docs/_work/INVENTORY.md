# Stock Mind repository inventory

**Review basis:** working tree at `8eb3288bba38ed677f0b5848c59b7858730d3727` on `main`, repository remote `https://github.com/taimaafreahat4/MasterPeace_mvc.git`. Recent Git history shows feature commits through 18 Dec 2026. The tree had 98 modified/untracked entries when reviewed; this inventory describes the reviewed working tree, not only the last commit.

**Scope and caveats:** This is a code/config/test inventory. “Implemented” means a code path exists; external-provider availability, database migration state, user acceptance, deployment, and operational results are called out separately. No credentials are reproduced.

## Technology and manifests

| Area | Evidence / value |
|---|---|
| Web runtime | `StockMind.csproj`: `net10.0`; ASP.NET Core MVC and Razor views. |
| Data | EF Core Design, Tools and SQL Server provider 10.0.15; SQL Server connection string key `ConnectionStrings:StockMind`. |
| Other packages | MailKit 5.0.0; QRCoder 1.7.0; QuestPDF 2026.9.2; Microsoft.ML.OnnxRuntime 1.32.0; SkiaSharp 3.119.2. |
| Tests | xUnit 2.9.3; Microsoft.AspNetCore.Mvc.Testing 10.0.15; Microsoft.NET.Test.Sdk 17.14.1; xunit.runner.visualstudio 3.1.5. |
| EF tooling | `dotnet-ef` tool manifest version 10.0.14. |
| Frontend | Razor, HTML, CSS, JavaScript; no package.json, Angular/Vite/React build manifest located. |
| History | `git log` shows feature commits dated 04–18 Dec 2026 and author labels Taimaa / taimaafreahat4. This is repository attribution, not an approved roster. |

## Roles and permissions

| Actor / role | Browse public marketplace | Purchase / own orders | Seller tools / own store | Admin operations |
|---|---|---|---|---|
| Visitor | Yes | No authenticated purchase record | No | No |
| Buyer | Yes | Cart, checkout, own invoices/orders/feedback | No by role; can create a seller account separately | No |
| Seller | Yes | Can use buyer purchase flows for marketplace stores; own buyer/seller data is ownership-scoped | Own products, listings, branches, inventory, sales, reports, AI tools, subscriptions and finance | No |
| Administrator | Yes | Can inspect/administer order workflows as explicitly authorized | Moderation and seller support; not seller-owned workspace | User/store/product/feedback moderation, delivery/admin, reports, settlements, settings and support |

Authorization is enforced by ASP.NET Core authentication/authorization attributes and per-record ownership checks. `Program.cs` adds a global `AutoValidateAntiforgeryTokenAttribute`. Individual controller actions may further restrict methods or roles.

## Server-rendered pages and static preview routes

The view tree contains **71 non-preview controller Razor views** (excluding underscore partials and view components) and **40 static preview pages**. Default MVC pattern is `/{controller=Home}/{action=Index}/{id?}`; several legacy aliases redirect to MVC routes. The view list does not count shared layout/components as pages.

| Route / route family | View/action | Access | Purpose / evidence |
|---|---|---|---|
| /Account/GoogleComplete | Account/GoogleComplete | Public | Razor view; MVC route/action and authorization are defined in controller. |
| /Account/Login | Account/Login | Public | Razor view; MVC route/action and authorization are defined in controller. |
| /Account/Register | Account/Register | Public | Razor view; MVC route/action and authorization are defined in controller. |
| /Admin/Index | Admin/Index | Administrator | Razor view; MVC route/action and authorization are defined in controller. |
| /Admin/Products | Admin/Products | Administrator | Razor view; MVC route/action and authorization are defined in controller. |
| /Admin/Sellers | Admin/Sellers | Administrator | Razor view; MVC route/action and authorization are defined in controller. |
| /Admin/Settings | Admin/Settings | Administrator | Razor view; MVC route/action and authorization are defined in controller. |
| /Admin/Subscriptions | Admin/Subscriptions | Administrator | Razor view; MVC route/action and authorization are defined in controller. |
| /Admin/Support | Admin/Support | Administrator | Razor view; MVC route/action and authorization are defined in controller. |
| /Admin/Users | Admin/Users | Administrator | Razor view; MVC route/action and authorization are defined in controller. |
| /AdminCommunication/Index | AdminCommunication/Index | Administrator | Razor view; MVC route/action and authorization are defined in controller. |
| /AdminCommunication/Thread | AdminCommunication/Thread | Administrator | Razor view; MVC route/action and authorization are defined in controller. |
| /Buyer/Index | Buyer/Index | Buyer/Seller authenticated (action-specific) | Razor view; MVC route/action and authorization are defined in controller. |
| /Cart/Checkout | Cart/Checkout | Buyer/Seller authenticated (action-specific) | Razor view; MVC route/action and authorization are defined in controller. |
| /Cart/Index | Cart/Index | Buyer/Seller authenticated (action-specific) | Razor view; MVC route/action and authorization are defined in controller. |
| /Delivery/Admin | Delivery/Admin | Buyer/Seller/Admin; action-specific | Razor view; MVC route/action and authorization are defined in controller. |
| /Delivery/Confirm | Delivery/Confirm | Buyer/Seller/Admin; action-specific | Razor view; MVC route/action and authorization are defined in controller. |
| /Delivery/Evidence | Delivery/Evidence | Buyer/Seller/Admin; action-specific | Razor view; MVC route/action and authorization are defined in controller. |
| /Delivery/SellerProof | Delivery/SellerProof | Buyer/Seller/Admin; action-specific | Razor view; MVC route/action and authorization are defined in controller. |
| /Delivery/Verify | Delivery/Verify | Buyer/Seller/Admin; action-specific | Razor view; MVC route/action and authorization are defined in controller. |
| /DemandForecast/Index | DemandForecast/Index | Seller | Razor view; MVC route/action and authorization are defined in controller. |
| /home/about.html | Home/About | Public | Razor view; MVC route/action and authorization are defined in controller. |
| /Home/Feedback | Home/Feedback | Public | Razor view; MVC route/action and authorization are defined in controller. |
| /Home/Help | Home/Help | Public | Razor view; MVC route/action and authorization are defined in controller. |
| /home/index.html | Home/Index | Public | Razor view; MVC route/action and authorization are defined in controller. |
| /Home/Policies | Home/Policies | Public | Razor view; MVC route/action and authorization are defined in controller. |
| /Home/Privacy | Home/Privacy | Public | Razor view; MVC route/action and authorization are defined in controller. |
| /Home/Status | Home/Status | Public | Razor view; MVC route/action and authorization are defined in controller. |
| /Invoices/Details | Invoices/Details | Buyer/Seller authenticated (action-specific) | Razor view; MVC route/action and authorization are defined in controller. |
| /Invoices/Index | Invoices/Index | Buyer/Seller authenticated (action-specific) | Razor view; MVC route/action and authorization are defined in controller. |
| /Market/Details | Market/Details | Public | Razor view; MVC route/action and authorization are defined in controller. |
| /Market/Favorites | Market/Favorites | Public | Razor view; MVC route/action and authorization are defined in controller. |
| /Market | Market/Index | Public | Razor view; MVC route/action and authorization are defined in controller. |
| /Orders/Confirmation | Orders/Confirmation | Buyer/Seller authenticated (action-specific) | Razor view; MVC route/action and authorization are defined in controller. |
| /Orders/Details | Orders/Details | Buyer/Seller authenticated (action-specific) | Razor view; MVC route/action and authorization are defined in controller. |
| /Orders/Feedback | Orders/Feedback | Buyer/Seller authenticated (action-specific) | Razor view; MVC route/action and authorization are defined in controller. |
| /Orders/Index | Orders/Index | Buyer/Seller authenticated (action-specific) | Razor view; MVC route/action and authorization are defined in controller. |
| /Orders/Track | Orders/Track | Buyer/Seller authenticated (action-specific) | Razor view; MVC route/action and authorization are defined in controller. |
| /Profile/Edit | Profile/Edit | Buyer/Seller authenticated (action-specific) | Razor view; MVC route/action and authorization are defined in controller. |
| /Profile/Index | Profile/Index | Buyer/Seller authenticated (action-specific) | Razor view; MVC route/action and authorization are defined in controller. |
| /Profile/Notifications | Profile/Notifications | Buyer/Seller authenticated (action-specific) | Razor view; MVC route/action and authorization are defined in controller. |
| /Purchase/Index | Purchase/Index | Seller | Razor view; MVC route/action and authorization are defined in controller. |
| /Purchase/Report | Purchase/Report | Seller | Razor view; MVC route/action and authorization are defined in controller. |
| /Seller/Index | Seller/Index | Seller | Razor view; MVC route/action and authorization are defined in controller. |
| /Seller/Insights | Seller/Insights | Seller | Razor view; MVC route/action and authorization are defined in controller. |
| /Seller/Listings | Seller/Listings | Seller | Razor view; MVC route/action and authorization are defined in controller. |
| /Seller/PlanCheckout | Seller/PlanCheckout | Seller | Razor view; MVC route/action and authorization are defined in controller. |
| /Seller/PlanConfirmation | Seller/PlanConfirmation | Seller | Razor view; MVC route/action and authorization are defined in controller. |
| /Seller/Plans | Seller/Plans | Seller | Razor view; MVC route/action and authorization are defined in controller. |
| /Seller/SaleDetails | Seller/SaleDetails | Seller | Razor view; MVC route/action and authorization are defined in controller. |
| /Seller/Sales | Seller/Sales | Seller | Razor view; MVC route/action and authorization are defined in controller. |
| /Seller/StoreProfile | Seller/StoreProfile | Seller | Razor view; MVC route/action and authorization are defined in controller. |
| /Seller/SubscriptionHistory | Seller/SubscriptionHistory | Seller | Razor view; MVC route/action and authorization are defined in controller. |
| /Seller/Tools | Seller/Tools | Seller | Razor view; MVC route/action and authorization are defined in controller. |
| /SellerCommunication/Index | SellerCommunication/Index | Seller | Razor view; MVC route/action and authorization are defined in controller. |
| /SellerCommunication/Thread | SellerCommunication/Thread | Seller | Razor view; MVC route/action and authorization are defined in controller. |
| /SellerFinance/Index | SellerFinance/Index | Seller | Razor view; MVC route/action and authorization are defined in controller. |
| /SellerFinance/Statement | SellerFinance/Statement | Seller | Razor view; MVC route/action and authorization are defined in controller. |
| /SellerLocations/Index | SellerLocations/Index | Seller | Razor view; MVC route/action and authorization are defined in controller. |
| /Settings/Index | Settings/Index | Buyer/Seller authenticated (action-specific) | Razor view; MVC route/action and authorization are defined in controller. |
| /Shared/Error | Shared/Error | Public or action-specific; see controller authorization attribute | Razor view; MVC route/action and authorization are defined in controller. |
| /StoreReports/Index | StoreReports/Index | Administrator | Razor view; MVC route/action and authorization are defined in controller. |
| /StoreReports/Statement | StoreReports/Statement | Administrator | Razor view; MVC route/action and authorization are defined in controller. |
| /StoreReports/Store | StoreReports/Store | Administrator | Razor view; MVC route/action and authorization are defined in controller. |
| /Surplus/BulkReview | Surplus/BulkReview | Seller | Razor view; MVC route/action and authorization are defined in controller. |
| /Surplus/BundleReview | Surplus/BundleReview | Seller | Razor view; MVC route/action and authorization are defined in controller. |
| /Surplus/Center | Surplus/Center | Seller | Razor view; MVC route/action and authorization are defined in controller. |
| /Surplus/Complements | Surplus/Complements | Seller | Razor view; MVC route/action and authorization are defined in controller. |
| /Surplus/Index | Surplus/Index | Seller | Razor view; MVC route/action and authorization are defined in controller. |
| /Surplus/Report | Surplus/Report | Seller | Razor view; MVC route/action and authorization are defined in controller. |
| /Surplus/TransferReview | Surplus/TransferReview | Seller | Razor view; MVC route/action and authorization are defined in controller. |

### Static UI preview

| Preview URL | Action | Access model | Behavior |
|---|---|---|---|
| /admin/dashboard/dashboard.html | PreviewController.Page | Static preview; role simulation in browser assets | Preview assets/localStorage; no database persistence. |
| /admin/messages/messages.html | PreviewController.Page | Static preview; role simulation in browser assets | Preview assets/localStorage; no database persistence. |
| /admin/orders/orders.html | PreviewController.Page | Static preview; role simulation in browser assets | Preview assets/localStorage; no database persistence. |
| /admin/products/products.html | PreviewController.Page | Static preview; role simulation in browser assets | Preview assets/localStorage; no database persistence. |
| /admin/profile/profile.html | PreviewController.Page | Static preview; role simulation in browser assets | Preview assets/localStorage; no database persistence. |
| /admin/sellers/sellers.html | PreviewController.Page | Static preview; role simulation in browser assets | Preview assets/localStorage; no database persistence. |
| /admin/settings/settings.html | PreviewController.Page | Static preview; role simulation in browser assets | Preview assets/localStorage; no database persistence. |
| /admin/users/users.html | PreviewController.Page | Static preview; role simulation in browser assets | Preview assets/localStorage; no database persistence. |
| /buyer-dashboard/dashboard.html | PreviewController.Page | Static preview; role simulation in browser assets | Preview assets/localStorage; no database persistence. |
| /cart/cart.html | PreviewController.Page | Static preview; role simulation in browser assets | Preview assets/localStorage; no database persistence. |
| /category/category.html | PreviewController.Page | Static preview; role simulation in browser assets | Preview assets/localStorage; no database persistence. |
| /checkout/checkout.html | PreviewController.Page | Static preview; role simulation in browser assets | Preview assets/localStorage; no database persistence. |
| /checkout/confirmation/confirmation.html | PreviewController.Page | Static preview; role simulation in browser assets | Preview assets/localStorage; no database persistence. |
| /checkout/feedback/feedback.html | PreviewController.Page | Static preview; role simulation in browser assets | Preview assets/localStorage; no database persistence. |
| /checkout/tracking/tracking.html | PreviewController.Page | Static preview; role simulation in browser assets | Preview assets/localStorage; no database persistence. |
| /favorite/favorite.html | PreviewController.Page | Static preview; role simulation in browser assets | Preview assets/localStorage; no database persistence. |
| /home/about.html | PreviewController.Page | Static preview; role simulation in browser assets | Preview assets/localStorage; no database persistence. |
| /home/contact.html | PreviewController.Page | Static preview; role simulation in browser assets | Preview assets/localStorage; no database persistence. |
| /home/feedback.html | PreviewController.Page | Static preview; role simulation in browser assets | Preview assets/localStorage; no database persistence. |
| /home/help.html | PreviewController.Page | Static preview; role simulation in browser assets | Preview assets/localStorage; no database persistence. |
| /home/index.html | PreviewController.Page | Static preview; role simulation in browser assets | Preview assets/localStorage; no database persistence. |
| /home/policies.html | PreviewController.Page | Static preview; role simulation in browser assets | Preview assets/localStorage; no database persistence. |
| /login/forgot-password.html | PreviewController.Page | Static preview; role simulation in browser assets | Preview assets/localStorage; no database persistence. |
| /login/login.html | PreviewController.Page | Static preview; role simulation in browser assets | Preview assets/localStorage; no database persistence. |
| /login/reset-password.html | PreviewController.Page | Static preview; role simulation in browser assets | Preview assets/localStorage; no database persistence. |
| /login/signup.html | PreviewController.Page | Static preview; role simulation in browser assets | Preview assets/localStorage; no database persistence. |
| /profile/profile.html | PreviewController.Page | Static preview; role simulation in browser assets | Preview assets/localStorage; no database persistence. |
| /seller/stockmind_seller_center/add-product.html | PreviewController.Page | Static preview; role simulation in browser assets | Preview assets/localStorage; no database persistence. |
| /seller/stockmind_seller_center/ai-advisor.html | PreviewController.Page | Static preview; role simulation in browser assets | Preview assets/localStorage; no database persistence. |
| /seller/stockmind_seller_center/ai-tools.html | PreviewController.Page | Static preview; role simulation in browser assets | Preview assets/localStorage; no database persistence. |
| /seller/stockmind_seller_center/dashboard.html | PreviewController.Page | Static preview; role simulation in browser assets | Preview assets/localStorage; no database persistence. |
| /seller/stockmind_seller_center/inventory.html | PreviewController.Page | Static preview; role simulation in browser assets | Preview assets/localStorage; no database persistence. |
| /seller/stockmind_seller_center/marketplace.html | PreviewController.Page | Static preview; role simulation in browser assets | Preview assets/localStorage; no database persistence. |
| /seller/stockmind_seller_center/recommendations.html | PreviewController.Page | Static preview; role simulation in browser assets | Preview assets/localStorage; no database persistence. |
| /seller/stockmind_seller_center/seller-orders.html | PreviewController.Page | Static preview; role simulation in browser assets | Preview assets/localStorage; no database persistence. |
| /seller/stockmind_seller_center/store-profile.html | PreviewController.Page | Static preview; role simulation in browser assets | Preview assets/localStorage; no database persistence. |
| /seller/stockmind_seller_center/subscription-confirmation.html | PreviewController.Page | Static preview; role simulation in browser assets | Preview assets/localStorage; no database persistence. |
| /seller/stockmind_seller_center/subscription-payment.html | PreviewController.Page | Static preview; role simulation in browser assets | Preview assets/localStorage; no database persistence. |
| /seller/stockmind_seller_center/subscription.html | PreviewController.Page | Static preview; role simulation in browser assets | Preview assets/localStorage; no database persistence. |
| /settings/settings.html | PreviewController.Page | Static preview; role simulation in browser assets | Preview assets/localStorage; no database persistence. |

The preview profile uses `PreviewController` and `PreviewAssets`; its browser-localStorage state is not the database-backed MVC workflow. `Program.cs` also maps `/login/login.html`, `/login/signup.html`, buyer/cart/category/favorite paths, admin dashboard and seller-center HTML aliases to corresponding MVC controllers.

## Controller actions and API endpoints

The scanner found **104 controller action declarations**. For conventional routes, the path below is `/{Controller}/{Action}`; explicit route attributes are preserved where present. MVC form actions generally accept view models/form data and return a view, redirect, JSON status or file; check the cited action for the exact payload. `Action-specific` means method/class attributes and ownership checks are decisive.

| Verb | Path / conventional path | Controller action | Access | Purpose | Source |
|---|---|---|---|---|---|
| POST | /Account/Login | AccountController.Login | Public or action-specific; see controller authorization attribute | Login | AccountController.cs:36 |
| POST | /Account/Register | AccountController.Register | Public or action-specific; see controller authorization attribute | Register | AccountController.cs:87 |
| GET | /Account/ForgotPassword | AccountController.ForgotPassword | Public or action-specific; see controller authorization attribute | Forgot Password | AccountController.cs:170 |
| POST | /Account/ForgotPassword | AccountController.ForgotPassword | Public or action-specific; see controller authorization attribute | Forgot Password | AccountController.cs:178 |
| GET | /Account/ResetPassword | AccountController.ResetPassword | Public or action-specific; see controller authorization attribute | Reset Password | AccountController.cs:266 |
| POST | /Account/ResetPassword | AccountController.ResetPassword | Public or action-specific; see controller authorization attribute | Reset Password | AccountController.cs:275 |
| POST | /AdminCommunication/Start | AdminCommunicationController.Start | Administrator | Start | AdminCommunicationController.cs:69 |
| POST | /AdminCommunication/Reply | AdminCommunicationController.Reply | Administrator | Reply | AdminCommunicationController.cs:88 |
| POST | /AdminCommunication/SetStatus | AdminCommunicationController.SetStatus | Administrator | Set Status | AdminCommunicationController.cs:108 |
| GET | /AdminCommunication/Poll | AdminCommunicationController.Poll | Administrator | Poll | AdminCommunicationController.cs:122 |
| POST | /Admin/Moderate | AdminController.Moderate | Administrator | Moderate | AdminController.cs:113 |
| POST | /Admin/CreateRecommendationDemo | AdminController.CreateRecommendationDemo | Administrator | Create Recommendation Demo | AdminController.cs:129 |
| POST | /Admin/UserStatus | AdminController.UserStatus | Administrator | User Status | AdminController.cs:169 |
| POST | /Admin/Verify | AdminController.Verify | Administrator | Verify | AdminController.cs:181 |
| GET | /admin/messages/messages.html | AdminController.Messages | Administrator | Messages | AdminController.cs:202 |
| POST | /Admin/Close | AdminController.Close | Administrator | Close | AdminController.cs:232 |
| POST | /Admin/ModerateFeedback | AdminController.ModerateFeedback | Administrator | Moderate Feedback | AdminController.cs:243 |
| POST | /Admin/Ship | AdminController.Ship | Administrator | Ship | AdminController.cs:268 |
| POST | /Admin/ScheduleDelivery | AdminController.ScheduleDelivery | Administrator | Schedule Delivery | AdminController.cs:310 |
| POST | /Admin/ConfirmCash | AdminController.ConfirmCash | Administrator | Confirm Cash | AdminController.cs:357 |
| POST | /Admin/ConfirmSubscription | AdminController.ConfirmSubscription | Administrator | Confirm Subscription | AdminController.cs:380 |
| POST | /Admin/ImportGoogleClient | AdminController.ImportGoogleClient | Administrator | Import Google Client | AdminController.cs:414 |
| POST | /Admin/SaveEmailDeliverySettings | AdminController.SaveEmailDeliverySettings | Administrator | Save Email Delivery Settings | AdminController.cs:424 |
| POST | /Admin/TestEmailDelivery | AdminController.TestEmailDelivery | Administrator | Test Email Delivery | AdminController.cs:502 |
| POST | /Admin/TestEmailConnection | AdminController.TestEmailConnection | Administrator | Test Email Connection | AdminController.cs:527 |
| POST | /Admin/Settings | AdminController.Settings | Administrator | Settings | AdminController.cs:556 |
| POST | /Cart/Set | CartController.Set | Public or action-specific; see controller authorization attribute | Set | CartController.cs:56 |
| POST | /Cart/Checkout | CartController.Checkout | Public or action-specific; see controller authorization attribute | Checkout | CartController.cs:179 |
| POST | /Cart/PreparePayPal | CartController.PreparePayPal | Public or action-specific; see controller authorization attribute | Prepare Pay Pal | CartController.cs:244 |
| POST | /Cart/CapturePayPal | CartController.CapturePayPal | Public or action-specific; see controller authorization attribute | Capture Pay Pal | CartController.cs:287 |
| GET | /customer-ai | CustomerAIController.Status | Public or action-specific; see controller authorization attribute | Status | CustomerAIController.cs:21 |
| POST | /customer-ai | CustomerAIController.Voice | Public or action-specific; see controller authorization attribute | Voice | CustomerAIController.cs:27 |
| POST | /customer-ai | CustomerAIController.Chat | Public or action-specific; see controller authorization attribute | Chat | CustomerAIController.cs:51 |
| POST | /customer-ai | CustomerAIController.Generate | Public or action-specific; see controller authorization attribute | Generate | CustomerAIController.cs:74 |
| GET | /customer-ai | CustomerAIController.Conversations | Public or action-specific; see controller authorization attribute | Conversations | CustomerAIController.cs:85 |
| GET | /customer-ai | CustomerAIController.Conversation | Public or action-specific; see controller authorization attribute | Conversation | CustomerAIController.cs:110 |
| DELETE | /customer-ai | CustomerAIController.DeleteConversation | Public or action-specific; see controller authorization attribute | Delete Conversation | CustomerAIController.cs:117 |
| POST | /customer-ai | CustomerAIController.Feedback | Public or action-specific; see controller authorization attribute | Feedback | CustomerAIController.cs:121 |
| GET | /customer-ai | CustomerAIController.Image | Public or action-specific; see controller authorization attribute | Image | CustomerAIController.cs:128 |
| GET | /DemandForecast/Index | DemandForecastController.Index | Seller | Index | DemandForecastController.cs:15 |
| POST | /DemandForecast/Download | DemandForecastController.Download | Seller | Download | DemandForecastController.cs:45 |
| POST | /GoogleAccount/Start | GoogleAccountController.Start | Public or action-specific; see controller authorization attribute | Start | GoogleAccountController.cs:19 |
| GET | /GoogleAccount/Complete | GoogleAccountController.Complete | Public or action-specific; see controller authorization attribute | Complete | GoogleAccountController.cs:38 |
| POST | /GoogleAccount/Complete | GoogleAccountController.Complete | Public or action-specific; see controller authorization attribute | Complete | GoogleAccountController.cs:74 |
| GET | /Home/Index | HomeController.Index | Public or action-specific; see controller authorization attribute | Index | HomeController.cs:11 |
| GET | /Home/About | HomeController.About | Public or action-specific; see controller authorization attribute | About | HomeController.cs:53 |
| GET | /Home/Policies | HomeController.Policies | Public or action-specific; see controller authorization attribute | Policies | HomeController.cs:58 |
| GET | /Home/Help | HomeController.Help | Public or action-specific; see controller authorization attribute | Help | HomeController.cs:61 |
| GET | /home/contact.html | HomeController.Contact | Public or action-specific; see controller authorization attribute | Contact | HomeController.cs:64 |
| GET | /components/navbar.html | HomeController.Navbar | Public or action-specific; see controller authorization attribute | Navbar | HomeController.cs:67 |
| GET | /components/footer.html | HomeController.Footer | Public or action-specific; see controller authorization attribute | Footer | HomeController.cs:70 |
| GET | /Home/Feedback | HomeController.Feedback | Public or action-specific; see controller authorization attribute | Feedback | HomeController.cs:82 |
| POST | /Home/Feedback | HomeController.Feedback | Public or action-specific; see controller authorization attribute | Feedback | HomeController.cs:85 |
| POST | /home/contact.html | HomeController.Contact | Public or action-specific; see controller authorization attribute | Contact | HomeController.cs:101 |
| GET | /Invoices/Index | InvoicesController.Index | Buyer or Seller (owner-scoped) | Index | InvoicesController.cs:13 |
| GET | /Invoices/Details | InvoicesController.Details | Buyer or Seller (owner-scoped) | Details | InvoicesController.cs:40 |
| POST | /Market/Favorite | MarketController.Favorite | Public or action-specific; see controller authorization attribute | Favorite | MarketController.cs:206 |
| GET | /Orders/Track | OrdersController.Track | Administrator | Track | OrdersController.cs:56 |
| GET | /checkout/tracking/tracking.html | OrdersController.LegacyOrder | Buyer or Seller (owner-scoped) | Legacy Order | OrdersController.cs:127 |
| GET | /checkout/confirmation/confirmation.html | OrdersController.LegacyOrder | Buyer or Seller (owner-scoped) | Legacy Order | OrdersController.cs:128 |
| GET | /checkout/feedback/feedback.html | OrdersController.LegacyOrder | Buyer or Seller (owner-scoped) | Legacy Order | OrdersController.cs:129 |
| POST | /Profile/Index | ProfileController.Index | Authenticated user (ownership checked where applicable) | Index | ProfileController.cs:45 |
| POST | /Profile/Edit | ProfileController.Edit | Authenticated user (ownership checked where applicable) | Edit | ProfileController.cs:88 |
| GET | /Profile/UnreadNotificationCount | ProfileController.UnreadNotificationCount | Authenticated user (ownership checked where applicable) | Unread Notification Count | ProfileController.cs:171 |
| GET | /Profile/NotificationInbox | ProfileController.NotificationInbox | Authenticated user (ownership checked where applicable) | Notification Inbox | ProfileController.cs:175 |
| POST | /Profile/Read | ProfileController.Read | Authenticated user (ownership checked where applicable) | Read | ProfileController.cs:212 |
| POST | /Purchase/Index | PurchaseController.Index | Seller | Index | PurchaseController.cs:81 |
| POST | /Purchase/RecordOutcome | PurchaseController.RecordOutcome | Seller | Record Outcome | PurchaseController.cs:236 |
| POST | /Purchase/EnhancePhoto | PurchasePhotosController.Enhance | Seller | Enhance | PurchasePhotosController.cs:14 |
| POST | /SellerCommunication/Start | SellerCommunicationController.Start | Seller | Start | SellerCommunicationController.cs:55 |
| POST | /SellerCommunication/Reply | SellerCommunicationController.Reply | Seller | Reply | SellerCommunicationController.cs:74 |
| GET | /SellerCommunication/Poll | SellerCommunicationController.Poll | Seller | Poll | SellerCommunicationController.cs:94 |
| POST | /Seller/Edit | SellerController.Edit | Seller | Edit | SellerController.cs:154 |
| POST | /Seller/Archive | SellerController.Archive | Seller | Archive | SellerController.cs:269 |
| GET | /Seller/SaleDetails | SellerController.SaleDetails | Seller | Sale Details | SellerController.cs:287 |
| POST | /Seller/StoreProfile | SellerController.StoreProfile | Seller | Store Profile | SellerController.cs:312 |
| POST | /Seller/Analyze | SellerController.Analyze | Seller | Analyze | SellerController.cs:353 |
| POST | /SellerFinance/PreparePayPalPayment | SellerFinanceController.PreparePayPalPayment | Seller | Prepare Pay Pal Payment | SellerFinanceController.cs:84 |
| POST | /SellerFinance/CapturePayPalPayment | SellerFinanceController.CapturePayPalPayment | Seller | Capture Pay Pal Payment | SellerFinanceController.cs:169 |
| POST | /SellerLocations/Create | SellerLocationsController.Create | Seller | Create | SellerLocationsController.cs:39 |
| POST | /SellerLocations/Add | SellerLocationsController.Add | Seller | Add | SellerLocationsController.cs:85 |
| POST | /SellerLocations/UpdateStock | SellerLocationsController.UpdateStock | Seller | Update Stock | SellerLocationsController.cs:105 |
| POST | /Settings/Index | SettingsController.Index | Authenticated user (ownership checked where applicable) | Index | SettingsController.cs:24 |
| GET | /StoreReports/Snapshot | StoreReportsController.Snapshot | Administrator | Snapshot | StoreReportsController.cs:21 |
| POST | /StoreReports/Finalize | StoreReportsController.Finalize | Administrator | Finalize | StoreReportsController.cs:143 |
| POST | /StoreReports/RecordRefund | StoreReportsController.RecordRefund | Administrator | Record Refund | StoreReportsController.cs:180 |
| GET | /Surplus/Center | SurplusController.Center | Seller | Center | SurplusController.cs:26 |
| POST | /Surplus/AnalyzeCatalogBundles | SurplusController.AnalyzeCatalogBundles | Seller | Analyze Catalog Bundles | SurplusController.cs:30 |
| GET | /Surplus/Complements | SurplusController.Complements | Seller | Complements | SurplusController.cs:568 |
| POST | /Surplus/SaveComplement | SurplusController.SaveComplement | Seller | Save Complement | SurplusController.cs:582 |
| POST | /Surplus/RemoveComplement | SurplusController.RemoveComplement | Seller | Remove Complement | SurplusController.cs:619 |
| GET | /Surplus/ReviewTransfer | SurplusController.ReviewTransfer | Seller | Review Transfer | SurplusController.cs:632 |
| POST | /Surplus/ConfirmTransfer | SurplusController.ConfirmTransfer | Seller | Confirm Transfer | SurplusController.cs:659 |
| POST | /Surplus/AcceptOutfitPair | SurplusController.AcceptOutfitPair | Seller | Accept Outfit Pair | SurplusController.cs:715 |
| POST | /Surplus/AcceptCatalogPair | SurplusController.AcceptCatalogPair | Seller | Accept Catalog Pair | SurplusController.cs:721 |
| POST | /Surplus/PrepareOutfitExample | SurplusController.PrepareOutfitExample | Seller | Prepare Outfit Example | SurplusController.cs:765 |
| GET | /Surplus/ReviewBundle | SurplusController.ReviewBundle | Seller | Review Bundle | SurplusController.cs:790 |
| POST | /Surplus/ConfirmBundle | SurplusController.ConfirmBundle | Seller | Confirm Bundle | SurplusController.cs:836 |
| POST | /Surplus/SubmitBundle | SurplusController.SubmitBundle | Seller | Submit Bundle | SurplusController.cs:886 |
| POST | /Surplus/CancelBundle | SurplusController.CancelBundle | Seller | Cancel Bundle | SurplusController.cs:933 |
| GET | /Surplus/ReviewBulkListing | SurplusController.ReviewBulkListing | Seller | Review Bulk Listing | SurplusController.cs:962 |
| POST | /Surplus/ConfirmBulkListing | SurplusController.ConfirmBulkListing | Seller | Confirm Bulk Listing | SurplusController.cs:985 |
| POST | /Surplus/Index | SurplusController.Index | Seller | Index | SurplusController.cs:1048 |
| GET | /Surplus/ReportTranslation | SurplusController.ReportTranslation | Seller | Report Translation | SurplusController.cs:1159 |

### Explicit customer AI API contract

| Verb | Path | Request / response summary | Access / implementation |
|---|---|---|---|
| GET | /api/customer-ai/status | Public status endpoint; reports configured provider/voice/visual/generation capability. | `CustomerAIController.Status`; AI settings/options. |
| POST | /api/customer-ai/messages/{id}/voice | Long message id; voice request data and provider settings; returns audio/result or controlled status. | `CustomerAIController.Voice`; rate-limited, provider-configured, owner scope. |
| POST | /api/customer-ai/chat | Multipart/text request: conversationId, message, optional image, uiLanguage, voiceTurn, pageListingId, referencedListingId. Returns answer, intent, links/product cards, conversation id/status. | `CustomerAIController.Chat`; `[AllowAnonymous]` with signed-user/guest conversation ownership. |
| POST | /api/customer-ai/images/generate | Prompt and optional conversation ID; returns generated image metadata/URL or provider error. | `CustomerAIController.Generate`; configuration and request checks. |
| GET | /api/customer-ai/conversations | Lists conversations scoped to current user or guest session. | `CustomerAIController.Conversations`; ownership-scoped. |
| GET | /api/customer-ai/conversations/{id} | Loads one permitted conversation with messages/results. | `CustomerAIController.Conversation`; owner check. |
| DELETE | /api/customer-ai/conversations/{id} | Deletes/archives permitted conversation state. | `CustomerAIController.DeleteConversation`; owner check. |
| POST | /api/customer-ai/messages/feedback | Message ID, rating and optional comment; returns saved feedback status. | `CustomerAIController.Feedback`; validates message ownership. |
| GET | /api/customer-ai/images/{key} | Serves an allowed generated/upload image by storage key. | `CustomerAIController.Image`; key resolution/ownership policy in service. |

### Other controller groups

| Group | Representative routes/actions | Access and behavior |
|---|---|---|
| Account | `/Account/Login`, `/Account/Register`, `/Account/ForgotPassword`, `/Account/ResetPassword` (GET/POST) | Public entry with server validation, password hashing and recovery token controls. |
| Marketplace / cart | `/Market`, `/Market/Details`, `/Market/Favorites`, `/Cart`, `/Cart/Checkout`; cart and PayPal prepare/capture POSTs | Public browsing; state changes validated; purchase requires buyer/seller-allowed authenticated flow. |
| Buyer orders / invoices | `/Buyer`, `/Orders/Index`, `/Orders/Track`, `/Invoices/Index`, `/Invoices/Details` | Authenticated, ownership-scoped buyer/seller records. |
| Seller workspace | `/Seller`, `/Seller/Listings`, `/Seller/Sales`, `/Seller/StoreProfile`, `/Seller/Tools`, `/Seller/Insights`, `/Seller/Plans`, `/SellerFinance`, `/SellerLocations`, `/DemandForecast`, `/Purchase`, `/Surplus` | Seller role, seller-owned data and explicit confirmation for listing/bundle/transfer/payment changes. |
| Admin operations | `/Admin`, `/Admin/Products`, `/Admin/Sellers`, `/Admin/Users`, `/Admin/Settings`, `/Admin/Subscriptions`, `/Admin/Support`, `/StoreReports`, `/Delivery/Admin` | Admin-role checks; moderation, support, financial and delivery operations. |
| Messaging | `/SellerCommunication` and `/AdminCommunication` start/reply/poll/status actions | Seller/admin participation and conversation ownership rules. |
| Orders / delivery | Order tracking, shipment updates, confirmation, evidence, OTP verify and admin mediation | Role- and order-scoped; anti-forgery, rate-limit and evidence checks. |

## External services and in-process libraries

| Service / library | Use / config key names | Implementation status and boundary |
|---|---|---|
| SQL Server / EF Core | `ConnectionStrings:StockMind`; migrations in `Migrations/`, context `Data/StockMindDb.cs` | Core persistent store; actual DB, migration and backup availability depend on environment. |
| PayPal Orders v2 | `PayPal:Environment`, `ClientId`, `ClientSecret`, `Currency`, `JODToUSDRate` | Server-side create/capture and amount/currency verification for checkout, subscriptions and grouped seller commission. |
| JoPACC | `JoPacc:BaseUrl` plus configured credentials | Subscription/sandbox adapter; provider access and sandbox completion not verified in this documentation run. |
| Google Gemini | `CustomerAI:Gemini:*` and photo-focus options | Chat, voice/vision capabilities when configured; API key is intentionally omitted. |
| NVIDIA NIM | `CustomerAI:Nemotron:*`, `CustomerAI:Flux:*` | Chat fallback / generated image calls when configured. |
| Ollama | `Ollama:BaseUrl`, model settings | Local seller AI; code requires loopback HTTP endpoint; runtime/model availability is environment-dependent. |
| ONNX U2Net / SkiaSharp | Local `App_Data/ai-models/u2net.onnx` model | Product photo enhancement; dimension, frame count, file length and model integrity checks appear in code. |
| SMTP / MailKit | `Smtp:Host`, `Port`, `EnableSsl`, `Username`, `Password`, `From`; `PasswordRecovery:PublicOrigin` | Password reset and delivery mail; SMTP server/account not validated as part of this test run. |
| Google OAuth | `Authentication:Google:ClientId`, `Authentication:Google:ClientSecret` | External account sign-in/link; redirect URI and consent setup remain deployment requirements. |
| QuestPDF | In-process PDF generation | Forecast and purchase-analysis report output. |
| QRCoder | In-process QR generation | QR content creation; no remote QR API. |
| Google Maps | Purchase map URL helper / external link | No maps API, location database service or geocoding integration evidenced; user-entered location data is not automatically market-demand data. |
| Cloud storage / CI/CD | None evidenced | No production object store or pipeline definition found. |

## Data model: every EF Core DbSet

`StockMindDb` exposes **53 DbSets**. Scalar property names are followed by C# CLR types. Navigation properties are listed separately. EF view projections and non-entity model classes are distinguished. Entity field detail in the project report Table 3.1 is derived from the scanner output and source model files.

| DbSet | Mapped type | Purpose | Key | Scalar fields: name:type | Navigation / relationship properties | Definition source |
|---|---|---|---|---|---|---|
| Addresses | Address | Address book record | AddressId:long | AddressId:long; UserId:long; RecipientName:string; Phone:string?; Country:string; City:string; StreetAddress:string; PostalCode:string?; IsDefault:bool | User:User | Models\Database\Address.cs |
| AdvisorAnalyses | AdvisorAnalysis | Purchase decision analysis evidence | AnalysisId:long | AnalysisId:long; SellerId:long; ProductName:string; CategoryId:int?; ProductImageUrl:string?; PurchaseQuantity:int?; PurchaseUnitCost:decimal?; ExpectedSellingPrice:decimal?; StoreLocation:string?; BusinessCategory:string?; StoreType:string?; TargetCustomers:string?; VisitorsPerDay:int?; Recommendation:string?; RiskScore:decimal?; AnalysisJson:string?; CreatedAt:DateTime; Category:Category?; Photo:byte[]?; PhotoType:string? | Seller:SellerProfile | Models\Database\AdvisorAnalysis.cs |
| AuditLogs | AuditLog | Administrator/security action log | See entity configuration | AuditId:long; ActorUserId:long?; ActionName:string; EntityName:string; EntityId:string?; DetailsJson:string?; CreatedAt:DateTime; ActorUser:User? |  | Models\Database\AuditLog.cs |
| Carts | Cart | Buyer cart | CartId:long | CartId:long; UserId:long; UpdatedAt:DateTime | CartItems:ICollection<CartItem>; User:User | Models\Database\Cart.cs |
| CartItems | CartItem | Cart line referencing a listing | CartItemId:long | CartItemId:long; CartId:long; ListingId:long; Quantity:int; AddedAt:DateTime | Cart:Cart; Listing:Listing | Models\Database\CartItem.cs |
| Categories | Category | Product category hierarchy | CategoryId:int | CategoryId:int; ParentCategoryId:int?; CategoryName:string; IsActive:bool; ParentCategory:Category? | AdvisorAnalyses:ICollection<AdvisorAnalysis>; InverseParentCategory:ICollection<Category>; Products:ICollection<Product> | Models\Database\Category.cs |
| Favorites | Favorite | Saved marketplace listing | FavoriteId:long | FavoriteId:long; UserId:long; ListingId:long; CreatedAt:DateTime | Listing:Listing; User:User | Models\Database\Favorite.cs |
| Inventories | Inventory | Aggregate stock and reorder fields | InventoryId:long | InventoryId:long; ProductId:long; AvailableQuantity:int; ReservedQuantity:int; ReorderLevel:int; UnitCost:decimal?; LastUpdated:DateTime | InventoryMovements:ICollection<InventoryMovement>; Product:Product | Models\Database\Inventory.cs |
| InventoryMovements | InventoryMovement | Stock adjustment/order movement | MovementId:long | MovementId:long; InventoryId:long; MovementType:string; QuantityChange:int; Reason:string?; ReferenceOrderId:long?; LocationId:long?; CreatedAt:DateTime; ReferenceOrder:Order?; Location:SellerLocation? | Inventory:Inventory | Models\Database\InventoryMovement.cs |
| SellerLocations | SellerLocation | Seller branch/fulfillment location | See entity configuration | LocationId:long; SellerId:long; Name:string; City:string?; Country:string?; Address:string?; IsPrimary:bool; IsActive:bool; CreatedAt:DateTime | Seller:SellerProfile; ProductInventories:ICollection<ProductLocationInventory>; InventoryMovements:ICollection<InventoryMovement>; FulfilledOrderItems:ICollection<OrderItem> | Models\Database\SellerLocation.cs |
| ProductLocationInventories | ProductLocationInventory | Stock by product and branch | ProductLocationInventoryId:long | ProductLocationInventoryId:long; ProductId:long; LocationId:long; AvailableQuantity:int; ReservedQuantity:int; IncomingQuantity:int; LastUpdated:DateTime; RowVersion:byte[]; Location:SellerLocation | Product:Product | Models\Database\ProductLocationInventory.cs |
| SellerProductComplements | SellerProductComplement | Seller-confirmed complementary items | See entity configuration | ComplementId:long; SellerId:long; ProductId:long; ComplementProductId:long; ProductUnitsPerBundle:int; ComplementUnitsPerBundle:int; ConfirmedReason:string; IsActive:bool; CreatedAt:DateTime | Seller:SellerProfile; Product:Product; ComplementProduct:Product | Models\Database\SellerProductComplement.cs |
| SellerBundleDrafts | SellerBundleDraft | Proposed bundle and its stock reservation | See entity configuration | BundleDraftId:long; SellerId:long; ProductId:long; ComplementProductId:long; LocationId:long; Quantity:int; ProductUnitsPerBundle:int; ComplementUnitsPerBundle:int; BundlePrice:decimal; ConfirmedReason:string; Status:string; CreatedAt:DateTime; Location:SellerLocation | Seller:SellerProfile; Product:Product; ComplementProduct:Product | Models\Database\SellerBundleDraft.cs |
| Listings | Listing | Public unit or whole-lot offer | ListingId:long | ListingId:long; ProductId:long; FulfillmentLocationId:long?; SellingMethod:string; UnitPrice:decimal?; LotPrice:decimal?; LotUnits:int?; MinOrderQuantity:int; ListingQuantity:int; Status:string; PublishedAt:DateTime?; ExpiresAt:DateTime?; FulfillmentLocation:SellerLocation? | CartItems:ICollection<CartItem>; Favorites:ICollection<Favorite>; OrderItems:ICollection<OrderItem>; Product:Product | Models\Database\Listing.cs |
| ModerationActions | ModerationAction | Product/review/feedback decision | ActionId:long | ActionId:long; ModeratorUserId:long; ProductId:long?; ReviewId:long?; FeedbackId:long?; ActionType:string; Reason:string?; CreatedAt:DateTime; Feedback:SiteFeedback?; Product:Product?; Review:Review? | ModeratorUser:User | Models\Database\ModerationAction.cs |
| Notifications | Notification | User alert | NotificationId:long | NotificationId:long; UserId:long; Title:string; Body:string; NotificationType:string?; IsRead:bool; CreatedAt:DateTime | User:User | Models\Database\Notification.cs |
| Orders | Order | Buyer order and shipping snapshot | OrderId:long | OrderId:long; OrderNumber:string; BuyerId:long?; GuestEmail:string?; ShippingName:string; ShippingPhone:string?; ShippingCountry:string; ShippingCity:string; ShippingAddress:string; DeliveryNotes:string?; Subtotal:decimal; ServiceFee:decimal; ShippingFee:decimal; GrandTotal:decimal; OrderStatus:string; EstimatedDeliveryDays:int?; EstimatedDeliveryAt:DateTime?; CreatedAt:DateTime; Buyer:User? | InventoryMovements:ICollection<InventoryMovement>; OrderItems:ICollection<OrderItem>; Payments:ICollection<Payment>; Shipments:ICollection<Shipment>; SiteFeedbacks:ICollection<SiteFeedback> | Models\Database\Order.cs |
| OrderItems | OrderItem | Order line and listing/price snapshot | OrderItemId:long | OrderItemId:long; OrderId:long; ListingId:long; SellerId:long; ProductNameSnapshot:string; SellingMethodSnapshot:string; Quantity:int; UnitsPerLot:int?; UnitPrice:decimal; LineTotal:decimal; FulfilledLocationId:long?; Review:Review?; FulfilledLocation:SellerLocation? | Listing:Listing; Order:Order; Seller:SellerProfile | Models\Database\OrderItem.cs |
| Payments | Payment | Marketplace or subscription payment | PaymentId:long | PaymentId:long; OrderId:long?; SubscriptionId:long?; UserId:long?; Amount:decimal; Currency:string; PaymentMethod:string; PaymentStatus:string; ProviderReference:string?; PaidAt:DateTime?; CreatedAt:DateTime; Order:Order?; Subscription:Subscription?; User:User? |  | Models\Database\Payment.cs |
| PlanFeatures | PlanFeature | Feature included in a subscription plan | FeatureId:int | FeatureId:int; FeatureName:string | Plans:ICollection<SubscriptionPlan> | Models\Database\PlanFeature.cs |
| Products | Product | Seller catalog item and approval state | ProductId:long | ProductId:long; SellerId:long; CategoryId:int; ProductName:string; Description:string?; ProductCondition:string; ApprovalStatus:string; SubmittedAt:DateTime?; ReviewedByUserId:long?; ReviewedAt:DateTime?; RejectionReason:string?; Sku:string?; Status:string; CreatedAt:DateTime; UpdatedAt:DateTime; Inventory:Inventory?; ReviewedByUser:User? | Category:Category; LocationInventories:ICollection<ProductLocationInventory>; Complements:ICollection<SellerProductComplement>; ComplementFor:ICollection<SellerProductComplement>; BundleDrafts:ICollection<SellerBundleDraft>; ComplementBundleDrafts:ICollection<SellerBundleDraft>; Listings:ICollection<Listing>; ModerationActions:ICollection<ModerationAction>; ProductImages:ICollection<ProductImage>; RecommendationAnalyses:ICollection<RecommendationAnalysis>; Seller:SellerProfile | Models\Database\Product.cs |
| ListingPhotos | ListingPhoto | Product photo held for analysis/draft | See entity configuration | ProductId:long; Content:byte[]; ContentType:string |  | Models\SellerMarketplace.cs |
| ProductImages | ProductImage | Product image metadata/reference | See entity configuration | ImageId:long; ProductId:long; ImageUrl:string; IsPrimary:bool; SortOrder:int | Product:Product | Models\Database\ProductImage.cs |
| RecommendationAnalyses | RecommendationAnalysis | Seller inventory recommendation evidence | RecommendationId:long | Photo:byte[]?; PhotoType:string?; RecommendationId:long; SellerId:long; InventoryProductId:long?; ProductName:string; ProductImageUrl:string?; QuantityOnHand:int?; SalesPerWeek:decimal?; SuggestedAction:string?; SuggestedDiscountPct:decimal?; ForecastJson:string?; AnalysisJson:string?; CreatedAt:DateTime; InventoryProduct:Product? | Seller:SellerProfile | Models\Database\AnalysisPhotos.cs |
| Reviews | Review | Buyer review of an order item | ReviewId:long | ReviewId:long; OrderItemId:long; ReviewerId:long; Rating:byte; Comment:string?; ApprovalStatus:string; ReviewedByUserId:long?; ReviewedAt:DateTime?; RejectionReason:string?; CreatedAt:DateTime; OrderItem:OrderItem; ReviewedByUser:User? | ModerationActions:ICollection<ModerationAction>; Reviewer:User | Models\Database\Review.cs |
| Roles | Role | Account role | RoleId:int | RoleId:int; RoleName:string | Users:ICollection<User> | Models\Database\Role.cs |
| SellerProfiles | SellerProfile | Seller store/profile | UserId:long | SellerId:long; UserId:long; StoreName:string; Description:string?; LogoUrl:string?; Country:string?; City:string?; LocationDetails:string?; BusinessCategory:string?; StoreType:string?; TargetCustomers:string?; AverageVisitorsPerDay:int?; VerificationStatus:string; CreatedAt:DateTime | AdvisorAnalyses:ICollection<AdvisorAnalysis>; OrderItems:ICollection<OrderItem>; Products:ICollection<Product>; Locations:ICollection<SellerLocation>; ProductComplements:ICollection<SellerProductComplement>; BundleDrafts:ICollection<SellerBundleDraft>; RecommendationAnalyses:ICollection<RecommendationAnalysis>; Shipments:ICollection<Shipment>; Subscriptions:ICollection<Subscription>; User:User | Models\Database\SellerProfile.cs |
| Shipments | Shipment | Order fulfillment record | ShipmentId:long | ShipmentId:long; OrderId:long; SellerId:long?; TrackingNumber:string?; Carrier:string?; ShipmentStatus:string; ShippedAt:DateTime?; DeliveredAt:DateTime?; Seller:SellerProfile? | Order:Order; ShipmentEvents:ICollection<ShipmentEvent> | Models\Database\Shipment.cs |
| ShipmentEvents | ShipmentEvent | Shipment event timeline | EventId:long | EventId:long; ShipmentId:long; Status:string; EventDescription:string?; EventLocation:string?; OccurredAt:DateTime; Shipment:Shipment |  | Models\Database\ShipmentEvent.cs |
| SiteFeedbacks | SiteFeedback | Public/site/order feedback | FeedbackId:long | FeedbackId:long; UserId:long?; SourceType:string; OrderId:long?; DisplayName:string?; ContactEmail:string?; Category:string?; Rating:byte?; Message:string; ApprovalStatus:string; SubmittedAt:DateTime; ReviewedByUserId:long?; ReviewedAt:DateTime?; RejectionReason:string?; Order:Order?; ReviewedByUser:User?; User:User? | ModerationActions:ICollection<ModerationAction> | Models\Database\SiteFeedback.cs |
| SiteSettings | SiteSetting | Persisted platform setting | SettingKey:string | SettingKey:string; SettingValue:string?; UpdatedByUserId:long?; UpdatedAt:DateTime; UpdatedByUser:User? |  | Models\Database\SiteSetting.cs |
| Subscriptions | Subscription | Seller plan enrollment | SubscriptionId:long | SubscriptionId:long; SellerId:long; PlanId:int; Status:string; StartAt:DateTime; EndAt:DateTime; PricePaid:decimal; CreatedAt:DateTime; Plan:SubscriptionPlan | Payments:ICollection<Payment>; Seller:SellerProfile | Models\Database\Subscription.cs |
| SubscriptionPlans | SubscriptionPlan | Plan definition and pricing | PlanId:int | PlanId:int; PlanCode:string; PlanName:string; DurationMonths:int; Price:decimal; Currency:string; IsActive:bool | Subscriptions:ICollection<Subscription>; Features:ICollection<PlanFeature> | Models\Database\SubscriptionPlan.cs |
| SupportTickets | SupportTicket | User/guest support request | UserId:long? | TicketId:long; UserId:long?; GuestEmail:string?; Subject:string; Message:string; TicketStatus:string; AssignedAdminId:long?; CreatedAt:DateTime; AssignedAdmin:User?; User:User? |  | Models\Database\SupportTicket.cs |
| Users | User | Account identity and status | UserId:long | UserId:long; RoleId:int; FullName:string; Email:string; PasswordHash:string; Phone:string?; AvatarUrl:string?; AccountStatus:string; EmailVerified:bool; CreatedAt:DateTime; UpdatedAt:DateTime; Cart:Cart?; Role:Role; SellerProfile:SellerProfile?; UserPreference:UserPreference? | Addresses:ICollection<Address>; AuditLogs:ICollection<AuditLog>; Favorites:ICollection<Favorite>; ModerationActions:ICollection<ModerationAction>; Notifications:ICollection<Notification>; Orders:ICollection<Order>; Payments:ICollection<Payment>; Products:ICollection<Product>; ReviewReviewedByUsers:ICollection<Review>; ReviewReviewers:ICollection<Review>; SiteFeedbackReviewedByUsers:ICollection<SiteFeedback>; SiteFeedbackUsers:ICollection<SiteFeedback>; SiteSettings:ICollection<SiteSetting>; SupportTicketAssignedAdmins:ICollection<SupportTicket>; SupportTicketUsers:ICollection<SupportTicket> | Models\Database\User.cs |
| UserPreferences | UserPreference | Notification preferences | UserId:long | UserId:long; OrderNotifications:bool; ShippingNotifications:bool; MarketingNotifications:bool | User:User | Models\Database\UserPreference.cs |
| MarketplaceCommissionEntries | MarketplaceCommissionEntry | Sales/refund commission ledger entry | See entity configuration | CommissionEntryId:long; SellerId:long; StatementId:long?; OrderId:long?; OrderItemId:long?; ProductId:long?; SourcePaymentId:long?; RelatedEntryId:long?; EntryType:string; IdempotencyKey:string; StoreNameSnapshot:string; ProductNameSnapshot:string?; Currency:string; Quantity:int; UnitPrice:decimal; GrossProductSales:decimal; DiscountAmount:decimal; RefundAmount:decimal; NetProductSales:decimal; CommissionRate:decimal; CommissionAmount:decimal; SellerEarnings:decimal; PaymentStatusSnapshot:string; TransactionAt:DateTime; EligibilityAt:DateTime; SettlementMonth:DateTime; CreatedAt:DateTime; CreatedByUserId:long? |  | Models\Database\FinancialRecords.cs |
| MonthlyFinancialStatements | MonthlyFinancialStatement | Period-end seller summary | See entity configuration | StatementId:long; SellerId:long; StatementMonth:DateTime; StoreNameSnapshot:string; Currency:string; EligibleOrderCount:int; QuantitySold:int; GrossProductSales:decimal; DiscountAmount:decimal; RefundAmount:decimal; NetProductSales:decimal; CommissionRate:decimal; CommissionAmount:decimal; SellerEarnings:decimal; SettledAmount:decimal; OutstandingAmount:decimal; StatementStatus:string; GeneratedAt:DateTime; FinalizedAt:DateTime?; LastSettlementAt:DateTime? |  | Models\Database\FinancialRecords.cs |
| SettlementReceipts | SettlementReceipt | Recorded commission receipt | SettlementReceiptId:long | SettlementReceiptId:long; StatementId:long; Amount:decimal; Currency:string; PaymentMethod:string; ExternalReference:string?; ReceiptStatus:string; Notes:string?; RecordedByUserId:long; RecordedAt:DateTime; ConfirmedByUserId:long?; ConfirmedAt:DateTime? |  | Models\Database\FinancialRecords.cs |
| CommissionPaymentBatches | CommissionPaymentBatch | Aggregated seller commission PayPal payment | CommissionPaymentBatchId:Guid | CommissionPaymentBatchId:Guid; SellerId:long; JodAmount:decimal; PayPalAmount:decimal; PayPalCurrency:string; PaymentStatus:string; PayPalOrderId:string?; PayPalCaptureId:string?; CreatedAtUtc:DateTime; CapturedAtUtc:DateTime? |  | Models\Database\FinancialRecords.cs |
| SellerConversations | SellerConversation | Admin/seller thread | ConversationId:long | ConversationId:long; SellerId:long; AssignedAdminUserId:long?; Subject:string; Category:string; ConversationStatus:string; RelatedStatementId:long?; RelatedOrderId:long?; RelatedProductId:long?; CreatedAt:DateTime; UpdatedAt:DateTime; ArchivedAt:DateTime? |  | Models\Database\FinancialRecords.cs |
| SellerConversationMessages | SellerConversationMessage | Message in seller support thread | MessageId:long | MessageId:long; ConversationId:long; SenderUserId:long; SenderRole:string; MessageContent:string; SentAt:DateTime; ReadByAdminAt:DateTime?; ReadBySellerAt:DateTime? |  | Models\Database\FinancialRecords.cs |
| VwHomeFeedbacks | VwHomeFeedback | Read-only home feedback projection | Keyless view projection | FeedbackId:long; UserId:long?; DisplayName:string?; Category:string?; Rating:byte?; Message:string; SubmittedAt:DateTime |  | Models\Database\VwHomeFeedback.cs |
| VwPublicListings | VwPublicListing | Read-only public listing projection | Keyless view projection | ListingId:long; ProductId:long; SellingMethod:string; UnitPrice:decimal?; LotPrice:decimal?; LotUnits:int?; MinOrderQuantity:int; ListingQuantity:int; Status:string; PublishedAt:DateTime?; ExpiresAt:DateTime? |  | Models\Database\VwPublicListing.cs |
| RegistrationProfiles | RegistrationProfile | Registration display name and photo | UserId:long | UserId:long; Username:string; Photo:byte[]?; PhotoType:string? | User:User | Models\Database\RegistrationProfile.cs |
| GoogleAccountLinks | GoogleAccountLink | Google external subject link | Subject:string | Subject:string; UserId:long | User:User | Models\Database\GoogleAccountLink.cs |
| PasswordResetTokens | PasswordResetToken | Hashed one-time reset token | PasswordResetTokenId:long | PasswordResetTokenId:long; UserId:long; TokenHash:string; ExpiresAt:DateTime; CreatedAt:DateTime; UsedAt:DateTime? | User:User | Models\Database\PasswordResetToken.cs |
| CustomerAIConversations | CustomerAIConversation | Guest/user assistant conversation | ConversationId:long | ConversationId:long; UserId:long?; GuestSessionId:string?; Title:string; CreatedAt:DateTime; UpdatedAt:DateTime; IsArchived:bool | Messages:ICollection<CustomerAIMessage> | Models\Database\CustomerAIConversation.cs |
| CustomerAIMessages | CustomerAIMessage | Assistant or customer message | MessageId:long | MessageId:long; ConversationId:long; Role:string; Content:string; Intent:string?; Model:string?; Status:string; CreatedAt:DateTime; Conversation:CustomerAIConversation | Attachments:ICollection<CustomerAIAttachment>; ProductResults:ICollection<CustomerAIProductResult>; GeneratedImages:ICollection<CustomerAIGeneratedImage> | Models\Database\CustomerAIMessage.cs |
| CustomerAIAttachments | CustomerAIAttachment | Uploaded media metadata/storage key | AttachmentId:long | AttachmentId:long; MessageId:long; StorageKey:string; MimeType:string; FileSize:long; CreatedAt:DateTime; Message:CustomerAIMessage |  | Models\Database\CustomerAIAttachment.cs |
| CustomerAIProductResults | CustomerAIProductResult | Matched marketplace result | ResultId:long | ResultId:long; MessageId:long; ProductId:long; RankingScore:decimal; MatchReasons:string?; Message:CustomerAIMessage | Product:Product | Models\Database\CustomerAIProductResult.cs |
| CustomerAIGeneratedImages | CustomerAIGeneratedImage | Generated media metadata | GeneratedImageId:long | GeneratedImageId:long; MessageId:long; StorageKey:string; Prompt:string; Model:string; CreatedAt:DateTime; Message:CustomerAIMessage |  | Models\Database\CustomerAIGeneratedImage.cs |
| CustomerAIFeedback | CustomerAIFeedback | Answer rating and comment | FeedbackId:long | FeedbackId:long; MessageId:long; UserId:long?; Rating:byte; Comment:string?; CreatedAt:DateTime; Message:CustomerAIMessage |  | Models\Database\CustomerAIFeedback.cs |

Supporting non-DbSet model types also include `SellerFreePlan`, `SubscriptionCheckout`, and request/view models; see `Models/SubscriptionCheckout.cs`, `Models/CustomerAIModels.cs`, and controller view-model definitions.

## Business rules and workflows

| Rule area | Code-evidenced behavior | Evidence |
|---|---|---|
| Access / roles | Unauthenticated users can browse public pages; admin/seller/buyer actions use role and record-ownership restrictions. Seller can purchase as a buyer where the order routes allow buyer,seller. | `Program.cs`; controller authorization attributes; `OrdersController.cs`; `InvoicesController.cs`. |
| Product approval | Seller product submission is separate from publication; pending products are not public until admin approval. Rejection can carry a reason. | `SellerController.cs`; `AdminController.cs`; `MarketController.cs`; `Product` / `ModerationAction`. |
| Listing pricing | Listings represent unit or whole-lot offer. Whole lot uses one lot price and units-per-lot; cart/order records quantity and snapshots the offer terms. | `Listing`, `OrderItem`, `CartController.cs`, `WholeLotPricingTests.cs`. |
| Stock | Stock is represented by aggregate and branch records, available/reserved/incoming quantities and inventory movements. Order and branch updates use server-side persistence. | `Inventory.cs`, `ProductLocationInventory.cs`, `SellerLocationsController.cs`. |
| Order payment | Checkout supports COD and configured PayPal. PayPal capture is checked server-side for provider state, amount and currency. | `CartController.cs`, `PayPalPaymentService.cs`, payment tests. |
| Financial accounting | Commission entries snapshot sale/refund data, seller share and commission rate; statements aggregate by month and settlement receipts/payments reconcile outstanding balances. Current commission share is 30% platform / 70% seller in report code/UI. | `FinancialRecords.cs`, `CommissionAccountingService.cs`, `StoreReportsController.cs`, seller finance view/controller. |
| Grouped commission PayPal | A seller can prepare one payment batch for payable commission; active order can be reused safely; capture is verified and settlement allocation uses persistent batch state. | `SellerFinanceController.cs`, `PayPalPaymentService.cs`, `CommissionPaymentBatch`. |
| Password recovery | Generic known/unknown email response; random token stored hashed; expiration; newer request invalidates old active token; token can be used once; password policy validated. The suite tests 30-minute expiry. | `AccountController.cs`, `PasswordResetToken.cs`, `PasswordRecoveryIntegrationTests.cs`. |
| Delivery evidence | OTP is expiring, attempt-limited, one-use and salted; evidence is canonicalized/encrypted and tamper-tested; admins mediate exceptions. | `DeliveryController.cs`, `Services/Delivery*`, `DeliveryTests.cs`. |
| Rate limits | Configured policies include account requests (20/min), customer AI (15/min), delivery public endpoints (30/min), photo focus (6/min), and customer voice (10/min). | `Program.cs` rate limiter registration. |
| Forecast | Period options 7/30/60/90 days; historical input is delivered-unit count; free stock is on-hand less reserved; no/missing zero history is not reported as a confident estimate. | `DemandForecastService.cs`, `DemandForecastTests.cs`. |
| AI seller purchase analysis | Uses confirmed demand, historical sales, costs, margin, budget, lead time and uncertainty; explicit requests are not overridden by weak history; missing data differs from zero. | `PurchaseController.cs`, decision services, `PurchaseDecisionTests.cs`. |
| Assistant ownership / context | Guest and signed-in conversation scope is checked; product results are searched from catalog; private order/status facts are user-scoped; provider status is configuration-dependent. | `CustomerAIService*.cs`, `CustomerAIController.cs`, `CustomerAssistantTests.cs`. |
| Preview storage | Static preview stores selected state in browser storage and explicitly does not persist marketplace actions to SQL. | `Program.cs`, `PreviewAssets/`, README. |

## Non-functional and security evidence

| Concern | Evidence present | Unverified / limitation |
|---|---|---|
| Authentication | Cookie auth, role policies, account-status checks; Google OAuth adapter. | Production identity configuration, MFA and account recovery operations. |
| Request integrity | Global MVC anti-forgery filter; selected endpoint-specific validation and tests. | No independent security audit. |
| Secret management | User Secrets support and placeholder-only `appsettings.Local.example.json`. | Operator secret creation, rotation and deployment vault. |
| Transport / headers | Production HTTPS/HSTS; no-sniff, frame and referrer headers; strict delivery-page CSP, no-store. | Effective production reverse-proxy headers/TLS settings. |
| Personal data | AI conversation ownership, guest session scope, upload limits; password reset hash/expiry. | Retention schedule, privacy notice review, data-subject process. |
| i18n / theme | `ThemeHeadTagHelper` restores browser preference; `lang` and `dir` are set for English/Arabic; light/dark/system mode. | Full translation completeness and RTL screen-reader QA. |
| Responsive/accessibility | Responsive CSS and semantic forms exist. | No automated device/browser/accessibility audit output. |
| Reliability | Provider request timeouts, rate limits, controlled errors, hosted delivery maintenance and transaction controls. | No uptime/load/backup/restore metrics. |
| Caching | Delivery evidence routes set `Cache-Control: no-store`. | Other dynamic/private route cache policies need production review. |

## Test inventory

Found **36 xUnit test methods** across `10` test classes. The last verified run executed 55 cases; all passed. The method-level inventory below is source-derived.

| Test class | Attribute | Method | Source |
|---|---|---|---|
| CustomerAssistantTests | Fact | AssistantUnderstandsBroadArabicRequestsAndKeepsPrivateFactsScoped | Tests\StockMind.PasswordRecovery.Tests\CustomerAssistantTests.cs |
| DeliveryMaintenanceShutdownTests | Theory | StoppingAnIdleWorkerCompletesWithoutCancellationException | Tests\StockMind.PasswordRecovery.Tests\DeliveryMaintenanceShutdownTests.cs |
| DeliveryTests | Fact | OtpExpiryAttemptLockConsumptionAndSaltAreEnforced | Tests\StockMind.PasswordRecovery.Tests\DeliveryTests.cs |
| DeliveryTests | Fact | EvidenceCanonicalizationEncryptionAndTamperDetectionWork | Tests\StockMind.PasswordRecovery.Tests\DeliveryTests.cs |
| DeliveryTests | Theory | BuyerOtpSigningIsSingleUsePrivateAndImmutable | Tests\StockMind.PasswordRecovery.Tests\DeliveryTests.cs |
| DeliveryTests | Fact | ThreeWrongCodesLockOtpAndAdminMediatesIssues | Tests\StockMind.PasswordRecovery.Tests\DeliveryTests.cs |
| DeliveryTests | Fact | RateLimitIsEnforced | Tests\StockMind.PasswordRecovery.Tests\DeliveryTests.cs |
| DemandForecastTests | Theory | RangeUsesDeliveredUnitsAndSelectedPeriod | Tests\StockMind.PasswordRecovery.Tests\DemandForecastTests.cs |
| DemandForecastTests | Theory | MissingOrZeroSalesDoNotCreateAnEstimate | Tests\StockMind.PasswordRecovery.Tests\DemandForecastTests.cs |
| DemandForecastTests | Theory | ChartComparesDemandWithUnreservedStock | Tests\StockMind.PasswordRecovery.Tests\DemandForecastTests.cs |
| PasswordRecoveryIntegrationTests | Fact | ExistingAndUnknownEmailsShowTheSameGenericNotice | Tests\StockMind.PasswordRecovery.Tests\PasswordRecoveryIntegrationTests.cs |
| PasswordRecoveryIntegrationTests | Fact | InvalidEmailIsRejectedBeforeDelivery | Tests\StockMind.PasswordRecovery.Tests\PasswordRecoveryIntegrationTests.cs |
| PasswordRecoveryIntegrationTests | Fact | TokenIsRandomHashedExpiresInThirtyMinutesAndNewRequestInvalidatesOldToken | Tests\StockMind.PasswordRecovery.Tests\PasswordRecoveryIntegrationTests.cs |
| PasswordRecoveryIntegrationTests | Fact | ValidTokenChangesHashedPasswordOnceAndInvalidatesExistingLoginCookies | Tests\StockMind.PasswordRecovery.Tests\PasswordRecoveryIntegrationTests.cs |
| PasswordRecoveryIntegrationTests | Fact | MissingWrongAndExpiredTokensCannotChangePassword | Tests\StockMind.PasswordRecovery.Tests\PasswordRecoveryIntegrationTests.cs |
| PasswordRecoveryIntegrationTests | Fact | PasswordPolicyAndConfirmationAreEnforcedOnServer | Tests\StockMind.PasswordRecovery.Tests\PasswordRecoveryIntegrationTests.cs |
| ProductPhotoFocusTests | Fact | NativeVisionCoordinatesAreNormalizedBeforeCropping | Tests\StockMind.PasswordRecovery.Tests\ProductPhotoFocusTests.cs |
| ProductPhotoFocusTests | Theory | UncertainOrUnsafeFramingFallsBackToManualSelection | Tests\StockMind.PasswordRecovery.Tests\ProductPhotoFocusTests.cs |
| ProductPhotoFocusTests | Fact | MissingConfigurationDoesNotSendThePhoto | Tests\StockMind.PasswordRecovery.Tests\ProductPhotoFocusTests.cs |
| PurchaseDecisionTests | Fact | ConfirmedCustomersSupportAnAffordableProfitableOrderWithoutSalesHistory | Tests\StockMind.PasswordRecovery.Tests\PurchaseDecisionTests.cs |
| PurchaseDecisionTests | Fact | ExistingStockMustNotEraseUnfilledCustomerRequests | Tests\StockMind.PasswordRecovery.Tests\PurchaseDecisionTests.cs |
| PurchaseDecisionTests | Fact | LowHistoricalPaceMustNotOverrideExplicitConfirmedRequests | Tests\StockMind.PasswordRecovery.Tests\PurchaseDecisionTests.cs |
| PurchaseDecisionTests | Fact | AOneUnitTrialMustNotBeReducedToZero | Tests\StockMind.PasswordRecovery.Tests\PurchaseDecisionTests.cs |
| PurchaseDecisionTests | Fact | StableRecordedSalesDoNotRequireArbitraryTenPercentGrowth | Tests\StockMind.PasswordRecovery.Tests\PurchaseDecisionTests.cs |
| PurchaseDecisionTests | Fact | MissingDemandIsUncertaintyRatherThanEvidenceOfLoss | Tests\StockMind.PasswordRecovery.Tests\PurchaseDecisionTests.cs |
| PurchaseDecisionTests | Fact | LosingOrderIsRejectedEvenWhenCustomersAreConfirmed | Tests\StockMind.PasswordRecovery.Tests\PurchaseDecisionTests.cs |
| PurchaseDecisionTests | Fact | ZeroBudgetCannotFundAConfirmedOrder | Tests\StockMind.PasswordRecovery.Tests\PurchaseDecisionTests.cs |
| PurchaseDecisionTests | Fact | MissingBudgetIsNotReportedAsZeroBudget | Tests\StockMind.PasswordRecovery.Tests\PurchaseDecisionTests.cs |
| PurchaseDecisionTests | Fact | BudgetCapsEvenConfirmedQuantities | Tests\StockMind.PasswordRecovery.Tests\PurchaseDecisionTests.cs |
| PurchaseDecisionTests | Fact | LateArrivalIsDistinctFromAnUnprofitableOrder | Tests\StockMind.PasswordRecovery.Tests\PurchaseDecisionTests.cs |
| PurchaseDecisionTests | Fact | CategoryAveragesAloneCannotJustifyAFullOrder | Tests\StockMind.PasswordRecovery.Tests\PurchaseDecisionTests.cs |
| PurchaseDecisionTests | Fact | OnlineCostsIncludeCommissionShippingAndReturns | Tests\StockMind.PasswordRecovery.Tests\PurchaseDecisionTests.cs |
| PurchaseDecisionTests | Fact | InboundFreightIsOneShipmentTotalAndAllocatedAcrossPlannedUnits | Tests\StockMind.PasswordRecovery.Tests\PurchaseDecisionTests.cs |
| StoreReportTests | Fact | FinancialReportAndRefreshUseTheSameAppliedPeriod | Tests\StockMind.PasswordRecovery.Tests\StoreReportTests.cs |
| SurplusDecisionTests | Theory | StockDecisionOverridesContradictoryModelOutput | Tests\StockMind.PasswordRecovery.Tests\SurplusDecisionTests.cs |
| WholeLotPricingTests | Theory | SellerUnitPriceIsMultipliedOnceForWholeLotAndCart | Tests\StockMind.PasswordRecovery.Tests\WholeLotPricingTests.cs |

Run command:

```powershell
dotnet test .\Tests\StockMind.PasswordRecovery.Tests\StockMind.PasswordRecovery.Tests.csproj --no-restore --output C:\Temp\StockMindTestOutput --logger "console;verbosity=normal"
```

Separate-output build:

```powershell
dotnet build .\StockMind.csproj --no-restore --output C:\Temp\stockmind-compile-check
```

No Playwright/browser E2E project, CI workflow, or manual QA record was found. Manual acceptance cases in the project report are Not run.

## Configuration names (no values)

| Configuration name | Purpose / source |
|---|---|
| `ConnectionStrings:StockMind` | SQL Server connection. |
| `Authentication:Google:ClientId`, `Authentication:Google:ClientSecret` | Google external sign-in client. |
| `PasswordRecovery:PublicOrigin` | Public reset-link origin. |
| `Smtp:Host`, `Smtp:Port`, `Smtp:EnableSsl`, `Smtp:Username`, `Smtp:Password`, `Smtp:From` | SMTP sender configuration; no values copied. |
| `PayPal:Environment`, `PayPal:ClientId`, `PayPal:ClientSecret`, `PayPal:Currency`, `PayPal:JODToUSDRate` | PayPal client and JOD-to-provider currency conversion. |
| `JoPacc:BaseUrl` and configured provider credentials | JoPACC/sandbox service. |
| `Ollama:BaseUrl`, model/config settings | Local seller AI; BaseUrl must be loopback HTTP. |
| `CustomerAI:Enabled`, `CustomerAI:Gemini:*`, `CustomerAI:Nemotron:*`, `CustomerAI:Flux:*`, `CustomerAI:VisualSearch:*`, `CustomerAI:Security:*` | Customer chat, media, image generation, limits and provider selection. |
| `GoogleAccountSchema:Prepare` | Development-only Google-account schema preparation. |
| `SitePreview` | Selects static no-database preview pipeline. |

## Route and source references

- Controllers and request handlers: `Controllers/`.
- View routes and pages: `Views/`; static mock/preview route content: `Views/Preview/` and `PreviewAssets/`.
- Authentication, routing, rate limits, service configuration and headers: `Program.cs`.
- Persistence context, models and migrations: `Data/StockMindDb.cs`, `Models/Database/`, `Migrations/`, `Database/`.
- Purchase/forecast/AI/photo/payment services: `Services/`.
- Automated tests: `Tests/StockMind.PasswordRecovery.Tests/`.
- Setup and preview instructions: `README.md` and `appsettings.Local.example.json` (placeholder values only).
- Current commit and history: `git log`; repository remote is recorded above.
