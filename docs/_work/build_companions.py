from pathlib import Path
import re
from collections import defaultdict

ROOT=Path(__file__).resolve().parents[2]
WORK=ROOT/'docs'/'_work'
SCAN=WORK/'repo_scan.txt'
lines=SCAN.read_text(encoding='utf-8').splitlines()
repo='https://github.com/taimaafreahat4/MasterPeace_mvc.git'
commit='8eb3288bba38ed677f0b5848c59b7858730d3727'

def md_table(headers, rows):
    out=['| '+' | '.join(headers)+' |','|'+'|'.join(['---']*len(headers))+'|']
    for row in rows:
        out.append('| '+' | '.join(str(x).replace('|','\\|').replace('\n','<br>') for x in row)+' |')
    return '\n'.join(out)

def clean(s):
    return re.sub(r'`','\\`',s)

def role_for(controller, declaration):
    low=(controller+' '+declaration).lower()
    if 'roles = "admin' in low or controller in ('AdminController','AdminCommunicationController','StoreReportsController'):
        return 'Administrator'
    if 'roles = "seller' in low or controller in ('SellerController','SellerFinanceController','SellerLocationsController','SellerCommunicationController','DemandForecastController','PurchaseController','SurplusController','SellerListingDraft'):
        return 'Seller'
    if 'roles = "buyer,seller' in low:
        return 'Buyer or Seller (owner-scoped)'
    if '[authorize]' in low:
        return 'Authenticated user (ownership checked where applicable)'
    return 'Public or action-specific; see controller authorization attribute'

# DbSets and class property lists
dbset_begin=lines.index('# Database DbSets')+1
entity_begin=lines.index('# Entity classes and properties')
test_begin=lines.index('# Tests')
view_begin=lines.index('# View files')
dbsets=[x.strip() for x in lines[dbset_begin:entity_begin] if x.strip()]
props=defaultdict(list); source={}
for x in lines[entity_begin+1:test_begin]:
    bits=x.split(' | ')
    if len(bits)==3:
        src,name,p=bits
        source.setdefault(name,src)
        props[name].extend([z.strip() for z in p.split(', ') if z.strip()])

purpose={
 'Address':'Address book record','AdvisorAnalysis':'Purchase decision analysis evidence','AuditLog':'Administrator/security action log','Cart':'Buyer cart','CartItem':'Cart line referencing a listing','Category':'Product category hierarchy','Favorite':'Saved marketplace listing','Inventory':'Aggregate stock and reorder fields','InventoryMovement':'Stock adjustment/order movement','SellerLocation':'Seller branch/fulfillment location','ProductLocationInventory':'Stock by product and branch','SellerProductComplement':'Seller-confirmed complementary items','SellerBundleDraft':'Proposed bundle and its stock reservation','Listing':'Public unit or whole-lot offer','ModerationAction':'Product/review/feedback decision','Notification':'User alert','Order':'Buyer order and shipping snapshot','OrderItem':'Order line and listing/price snapshot','Payment':'Marketplace or subscription payment','PlanFeature':'Feature included in a subscription plan','Product':'Seller catalog item and approval state','ListingPhoto':'Product photo held for analysis/draft','ProductImage':'Product image metadata/reference','RecommendationAnalysis':'Seller inventory recommendation evidence','Review':'Buyer review of an order item','Role':'Account role','SellerProfile':'Seller store/profile','Shipment':'Order fulfillment record','ShipmentEvent':'Shipment event timeline','SiteFeedback':'Public/site/order feedback','SiteSetting':'Persisted platform setting','Subscription':'Seller plan enrollment','SubscriptionPlan':'Plan definition and pricing','SupportTicket':'User/guest support request','User':'Account identity and status','UserPreference':'Notification preferences','MarketplaceCommissionEntry':'Sales/refund commission ledger entry','MonthlyFinancialStatement':'Period-end seller summary','SettlementReceipt':'Recorded commission receipt','CommissionPaymentBatch':'Aggregated seller commission PayPal payment','SellerConversation':'Admin/seller thread','SellerConversationMessage':'Message in seller support thread','VwHomeFeedback':'Read-only home feedback projection','VwPublicListing':'Read-only public listing projection','RegistrationProfile':'Registration display name and photo','GoogleAccountLink':'Google external subject link','PasswordResetToken':'Hashed one-time reset token','CustomerAIConversation':'Guest/user assistant conversation','CustomerAIMessage':'Assistant or customer message','CustomerAIAttachment':'Uploaded media metadata/storage key','CustomerAIProductResult':'Matched marketplace result','CustomerAIGeneratedImage':'Generated media metadata','CustomerAIFeedback':'Answer rating and comment'}

entity_rows=[]
for item in dbsets:
    dbset,typ=item.split(':',1); name=typ.strip().split('.')[-1]
    allp=props.get(name,[])
    scalar=[]; nav=[]
    for entry in allp:
        prop=entry.split(':',1)[0]
        if 'ICollection<' in entry or (entry.split(':',1)[-1] in ['User','SellerProfile','Category','Product','Listing','Cart','Order','Inventory','Subscription','Review','Message','Conversation','Feedback','Location','Features','Plans']): nav.append(entry)
        else: scalar.append(entry)
    pk='Keyless view projection' if name.startswith('Vw') else next((e for e in scalar if e.split(':',1)[0] in (name+'Id','Id','UserId','Subject','SettingKey','FeatureId','PlanId','EventId','FeedbackId','ListingId','MovementId','AnalysisId','RecommendationId','ActionId','ReceiptId','ConversationId','MessageId','AttachmentId','ResultId','GeneratedImageId')), 'See entity configuration')
    entity_rows.append((dbset.strip(),name,purpose.get(name,'EF Core mapped data type'),pk,'; '.join(scalar),'; '.join(nav),source.get(name,'see `Data/StockMindDb.cs` configuration')))

# MVC action declarations in scanner output
actions=[]
for x in lines[:lines.index('# Database DbSets')]:
    if 'Controller.cs:' not in x: continue
    bits=x.split(' | ')
    if len(bits)<4: continue
    src,action,method,auth=(bits+[''])[:4]
    action_path=action.split('.')
    controller=action_path[0]
    action_name='.'.join(action_path[1:])
    m=re.match(r'(GET|POST|PUT|DELETE|PATCH)\s*(.*)',method.strip(),re.I)
    verb=m.group(1).upper() if m else 'MVC'
    declaration=m.group(2).strip() if m else method
    path=''
    mpath=re.search(r'"(/[^" ]*)"',declaration)
    if mpath: path=mpath.group(1)
    else:
        mpath=re.search(r'(/[A-Za-z0-9_./{}*:-]+)',declaration)
        path=mpath.group(1) if mpath else f'/{controller.removesuffix("Controller")}/{action_name.split(".")[0]}'
    purpose_text=re.sub(r'(?<!^)(?=[A-Z])',' ',action_name).replace('.',' ')
    auth_text=auth.strip() or 'No method-level attribute in scan; inspect controller/route source.'
    actions.append((verb,path,controller+'.'+action_name,role_for(controller,auth_text),purpose_text,src))

# Project pages are view files, kept separate from action/API definitions.
view_files=[]
for p in sorted((ROOT/'Views').rglob('*.cshtml')):
    if p.name.startswith('_') or 'Components' in p.parts: continue
    rel=p.relative_to(ROOT/'Views').as_posix()
    if rel.startswith('Preview/'):
        continue
    ctrl,view=rel[:-7].split('/',1)
    route='/'+ctrl+'/'+view
    if ctrl=='Home' and view=='Index': route='/home/index.html'
    if ctrl=='Home' and view=='About': route='/home/about.html'
    if ctrl=='Market' and view=='Index': route='/Market'
    roler=role_for(ctrl+'Controller','')
    if ctrl in ['Home','Market','Account']: roler='Public'
    elif ctrl in ['Buyer','Cart','Orders','Invoices','Profile','Settings']: roler='Buyer/Seller authenticated (action-specific)'
    elif ctrl in ['Admin','AdminCommunication','StoreReports']: roler='Administrator'
    elif ctrl in ['Seller','SellerFinance','SellerLocations','SellerCommunication','DemandForecast','Purchase','Surplus']: roler='Seller'
    elif ctrl=='Delivery': roler='Buyer/Seller/Admin; action-specific'
    view_files.append((route,ctrl+'/'+view,roler,'Razor view; MVC route/action and authorization are defined in controller.'))

preview=[]
for p in sorted((ROOT/'Views'/'Preview').rglob('*.cshtml')):
    if p.name.startswith('_') or 'components' in p.parts: continue
    rel=p.relative_to(ROOT/'Views'/'Preview').as_posix()
    route='/'+rel[:-7]+'.html'
    preview.append((route,'PreviewController.Page','Static preview; role simulation in browser assets','Preview assets/localStorage; no database persistence.'))

test_methods=[x for x in lines[test_begin+1:view_begin] if ' | ' in x]
test_rows=[]
for x in test_methods:
    src,kind,method=x.split(' | ')
    test_rows.append((Path(src).stem,kind,method,src))

parts=[]
parts += ['# Stock Mind repository inventory','',f'**Review basis:** working tree at `{commit}` on `main`, repository remote `{repo}`. Recent Git history shows feature commits through 18 Dec 2026. The tree had 98 modified/untracked entries when reviewed; this inventory describes the reviewed working tree, not only the last commit.','', '**Scope and caveats:** This is a code/config/test inventory. “Implemented” means a code path exists; external-provider availability, database migration state, user acceptance, deployment, and operational results are called out separately. No credentials are reproduced.','']
parts += ['## Technology and manifests','',md_table(['Area','Evidence / value'],[
 ('Web runtime','`StockMind.csproj`: `net10.0`; ASP.NET Core MVC and Razor views.'),
 ('Data','EF Core Design, Tools and SQL Server provider 10.0.15; SQL Server connection string key `ConnectionStrings:StockMind`.'),
 ('Other packages','MailKit 5.0.0; QRCoder 1.7.0; QuestPDF 2026.9.2; Microsoft.ML.OnnxRuntime 1.32.0; SkiaSharp 3.119.2.'),
 ('Tests','xUnit 2.9.3; Microsoft.AspNetCore.Mvc.Testing 10.0.15; Microsoft.NET.Test.Sdk 17.14.1; xunit.runner.visualstudio 3.1.5.'),
 ('EF tooling','`dotnet-ef` tool manifest version 10.0.14.'),
 ('Frontend','Razor, HTML, CSS, JavaScript; no package.json, Angular/Vite/React build manifest located.'),
 ('History','`git log` shows feature commits dated 04–18 Dec 2026 and author labels Taimaa / taimaafreahat4. This is repository attribution, not an approved roster.'),
])]
parts += ['','## Roles and permissions','',md_table(['Actor / role','Browse public marketplace','Purchase / own orders','Seller tools / own store','Admin operations'],[
 ('Visitor','Yes','No authenticated purchase record','No','No'),
 ('Buyer','Yes','Cart, checkout, own invoices/orders/feedback','No by role; can create a seller account separately','No'),
 ('Seller','Yes','Can use buyer purchase flows for marketplace stores; own buyer/seller data is ownership-scoped','Own products, listings, branches, inventory, sales, reports, AI tools, subscriptions and finance','No'),
 ('Administrator','Yes','Can inspect/administer order workflows as explicitly authorized','Moderation and seller support; not seller-owned workspace','User/store/product/feedback moderation, delivery/admin, reports, settlements, settings and support'),
])]
parts += ['','Authorization is enforced by ASP.NET Core authentication/authorization attributes and per-record ownership checks. `Program.cs` adds a global `AutoValidateAntiforgeryTokenAttribute`. Individual controller actions may further restrict methods or roles.','']

parts += ['## Server-rendered pages and static preview routes','',f'The view tree contains **{len(view_files)} non-preview controller Razor views** (excluding underscore partials and view components) and **{len(preview)} static preview pages**. Default MVC pattern is `/{{controller=Home}}/{{action=Index}}/{{id?}}`; several legacy aliases redirect to MVC routes. The view list does not count shared layout/components as pages.','',md_table(['Route / route family','View/action','Access','Purpose / evidence'],view_files)]
parts += ['','### Static UI preview','',md_table(['Preview URL','Action','Access model','Behavior'],preview)]
parts += ['','The preview profile uses `PreviewController` and `PreviewAssets`; its browser-localStorage state is not the database-backed MVC workflow. `Program.cs` also maps `/login/login.html`, `/login/signup.html`, buyer/cart/category/favorite paths, admin dashboard and seller-center HTML aliases to corresponding MVC controllers.','']

parts += ['## Controller actions and API endpoints','',f'The scanner found **{len(actions)} controller action declarations**. For conventional routes, the path below is `/{{Controller}}/{{Action}}`; explicit route attributes are preserved where present. MVC form actions generally accept view models/form data and return a view, redirect, JSON status or file; check the cited action for the exact payload. `Action-specific` means method/class attributes and ownership checks are decisive.','',md_table(['Verb','Path / conventional path','Controller action','Access','Purpose','Source'],actions)]
ai_api=[
 ('GET','/api/customer-ai/status','Public status endpoint; reports configured provider/voice/visual/generation capability.','`CustomerAIController.Status`; AI settings/options.'),
 ('POST','/api/customer-ai/messages/{id}/voice','Long message id; voice request data and provider settings; returns audio/result or controlled status.','`CustomerAIController.Voice`; rate-limited, provider-configured, owner scope.'),
 ('POST','/api/customer-ai/chat','Multipart/text request: conversationId, message, optional image, uiLanguage, voiceTurn, pageListingId, referencedListingId. Returns answer, intent, links/product cards, conversation id/status.','`CustomerAIController.Chat`; `[AllowAnonymous]` with signed-user/guest conversation ownership.'),
 ('POST','/api/customer-ai/images/generate','Prompt and optional conversation ID; returns generated image metadata/URL or provider error.','`CustomerAIController.Generate`; configuration and request checks.'),
 ('GET','/api/customer-ai/conversations','Lists conversations scoped to current user or guest session.','`CustomerAIController.Conversations`; ownership-scoped.'),
 ('GET','/api/customer-ai/conversations/{id}','Loads one permitted conversation with messages/results.','`CustomerAIController.Conversation`; owner check.'),
 ('DELETE','/api/customer-ai/conversations/{id}','Deletes/archives permitted conversation state.','`CustomerAIController.DeleteConversation`; owner check.'),
 ('POST','/api/customer-ai/messages/feedback','Message ID, rating and optional comment; returns saved feedback status.','`CustomerAIController.Feedback`; validates message ownership.'),
 ('GET','/api/customer-ai/images/{key}','Serves an allowed generated/upload image by storage key.','`CustomerAIController.Image`; key resolution/ownership policy in service.'),
]
parts += ['','### Explicit customer AI API contract','',md_table(['Verb','Path','Request / response summary','Access / implementation'],ai_api)]
parts += ['','### Other controller groups','',md_table(['Group','Representative routes/actions','Access and behavior'],[
 ('Account','`/Account/Login`, `/Account/Register`, `/Account/ForgotPassword`, `/Account/ResetPassword` (GET/POST)','Public entry with server validation, password hashing and recovery token controls.'),
 ('Marketplace / cart','`/Market`, `/Market/Details`, `/Market/Favorites`, `/Cart`, `/Cart/Checkout`; cart and PayPal prepare/capture POSTs','Public browsing; state changes validated; purchase requires buyer/seller-allowed authenticated flow.'),
 ('Buyer orders / invoices','`/Buyer`, `/Orders/Index`, `/Orders/Track`, `/Invoices/Index`, `/Invoices/Details`','Authenticated, ownership-scoped buyer/seller records.'),
 ('Seller workspace','`/Seller`, `/Seller/Listings`, `/Seller/Sales`, `/Seller/StoreProfile`, `/Seller/Tools`, `/Seller/Insights`, `/Seller/Plans`, `/SellerFinance`, `/SellerLocations`, `/DemandForecast`, `/Purchase`, `/Surplus`','Seller role, seller-owned data and explicit confirmation for listing/bundle/transfer/payment changes.'),
 ('Admin operations','`/Admin`, `/Admin/Products`, `/Admin/Sellers`, `/Admin/Users`, `/Admin/Settings`, `/Admin/Subscriptions`, `/Admin/Support`, `/StoreReports`, `/Delivery/Admin`','Admin-role checks; moderation, support, financial and delivery operations.'),
 ('Messaging','`/SellerCommunication` and `/AdminCommunication` start/reply/poll/status actions','Seller/admin participation and conversation ownership rules.'),
 ('Orders / delivery','Order tracking, shipment updates, confirmation, evidence, OTP verify and admin mediation','Role- and order-scoped; anti-forgery, rate-limit and evidence checks.'),
])]
parts += ['','## External services and in-process libraries','',md_table(['Service / library','Use / config key names','Implementation status and boundary'],[
 ('SQL Server / EF Core','`ConnectionStrings:StockMind`; migrations in `Migrations/`, context `Data/StockMindDb.cs`','Core persistent store; actual DB, migration and backup availability depend on environment.'),
 ('PayPal Orders v2','`PayPal:Environment`, `ClientId`, `ClientSecret`, `Currency`, `JODToUSDRate`','Server-side create/capture and amount/currency verification for checkout, subscriptions and grouped seller commission.'),
 ('JoPACC','`JoPacc:BaseUrl` plus configured credentials','Subscription/sandbox adapter; provider access and sandbox completion not verified in this documentation run.'),
 ('Google Gemini','`CustomerAI:Gemini:*` and photo-focus options','Chat, voice/vision capabilities when configured; API key is intentionally omitted.'),
 ('NVIDIA NIM','`CustomerAI:Nemotron:*`, `CustomerAI:Flux:*`','Chat fallback / generated image calls when configured.'),
 ('Ollama','`Ollama:BaseUrl`, model settings','Local seller AI; code requires loopback HTTP endpoint; runtime/model availability is environment-dependent.'),
 ('ONNX U2Net / SkiaSharp','Local `App_Data/ai-models/u2net.onnx` model','Product photo enhancement; dimension, frame count, file length and model integrity checks appear in code.'),
 ('SMTP / MailKit','`Smtp:Host`, `Port`, `EnableSsl`, `Username`, `Password`, `From`; `PasswordRecovery:PublicOrigin`','Password reset and delivery mail; SMTP server/account not validated as part of this test run.'),
 ('Google OAuth','`Authentication:Google:ClientId`, `Authentication:Google:ClientSecret`','External account sign-in/link; redirect URI and consent setup remain deployment requirements.'),
 ('QuestPDF','In-process PDF generation','Forecast and purchase-analysis report output.'),
 ('QRCoder','In-process QR generation','QR content creation; no remote QR API.'),
 ('Google Maps','Purchase map URL helper / external link','No maps API, location database service or geocoding integration evidenced; user-entered location data is not automatically market-demand data.'),
 ('Cloud storage / CI/CD','None evidenced','No production object store or pipeline definition found.'),
])]

parts += ['','## Data model: every EF Core DbSet','',f'`StockMindDb` exposes **{len(dbsets)} DbSets**. Scalar property names are followed by C# CLR types. Navigation properties are listed separately. EF view projections and non-entity model classes are distinguished. Entity field detail in the project report Table 3.1 is derived from the scanner output and source model files.','',md_table(['DbSet','Mapped type','Purpose','Key','Scalar fields: name:type','Navigation / relationship properties','Definition source'],entity_rows)]
parts += ['','Supporting non-DbSet model types also include `SellerFreePlan`, `SubscriptionCheckout`, and request/view models; see `Models/SubscriptionCheckout.cs`, `Models/CustomerAIModels.cs`, and controller view-model definitions.','']

parts += ['## Business rules and workflows','',md_table(['Rule area','Code-evidenced behavior','Evidence'],[
 ('Access / roles','Unauthenticated users can browse public pages; admin/seller/buyer actions use role and record-ownership restrictions. Seller can purchase as a buyer where the order routes allow buyer,seller.','`Program.cs`; controller authorization attributes; `OrdersController.cs`; `InvoicesController.cs`.'),
 ('Product approval','Seller product submission is separate from publication; pending products are not public until admin approval. Rejection can carry a reason.','`SellerController.cs`; `AdminController.cs`; `MarketController.cs`; `Product` / `ModerationAction`.'),
 ('Listing pricing','Listings represent unit or whole-lot offer. Whole lot uses one lot price and units-per-lot; cart/order records quantity and snapshots the offer terms.','`Listing`, `OrderItem`, `CartController.cs`, `WholeLotPricingTests.cs`.'),
 ('Stock','Stock is represented by aggregate and branch records, available/reserved/incoming quantities and inventory movements. Order and branch updates use server-side persistence.','`Inventory.cs`, `ProductLocationInventory.cs`, `SellerLocationsController.cs`.'),
 ('Order payment','Checkout supports COD and configured PayPal. PayPal capture is checked server-side for provider state, amount and currency.','`CartController.cs`, `PayPalPaymentService.cs`, payment tests.'),
 ('Financial accounting','Commission entries snapshot sale/refund data, seller share and commission rate; statements aggregate by month and settlement receipts/payments reconcile outstanding balances. Current commission share is 30% platform / 70% seller in report code/UI.','`FinancialRecords.cs`, `CommissionAccountingService.cs`, `StoreReportsController.cs`, seller finance view/controller.'),
 ('Grouped commission PayPal','A seller can prepare one payment batch for payable commission; active order can be reused safely; capture is verified and settlement allocation uses persistent batch state.','`SellerFinanceController.cs`, `PayPalPaymentService.cs`, `CommissionPaymentBatch`.'),
 ('Password recovery','Generic known/unknown email response; random token stored hashed; expiration; newer request invalidates old active token; token can be used once; password policy validated. The suite tests 30-minute expiry.','`AccountController.cs`, `PasswordResetToken.cs`, `PasswordRecoveryIntegrationTests.cs`.'),
 ('Delivery evidence','OTP is expiring, attempt-limited, one-use and salted; evidence is canonicalized/encrypted and tamper-tested; admins mediate exceptions.','`DeliveryController.cs`, `Services/Delivery*`, `DeliveryTests.cs`.'),
 ('Rate limits','Configured policies include account requests (20/min), customer AI (15/min), delivery public endpoints (30/min), photo focus (6/min), and customer voice (10/min).','`Program.cs` rate limiter registration.'),
 ('Forecast','Period options 7/30/60/90 days; historical input is delivered-unit count; free stock is on-hand less reserved; no/missing zero history is not reported as a confident estimate.','`DemandForecastService.cs`, `DemandForecastTests.cs`.'),
 ('AI seller purchase analysis','Uses confirmed demand, historical sales, costs, margin, budget, lead time and uncertainty; explicit requests are not overridden by weak history; missing data differs from zero.','`PurchaseController.cs`, decision services, `PurchaseDecisionTests.cs`.'),
 ('Assistant ownership / context','Guest and signed-in conversation scope is checked; product results are searched from catalog; private order/status facts are user-scoped; provider status is configuration-dependent.','`CustomerAIService*.cs`, `CustomerAIController.cs`, `CustomerAssistantTests.cs`.'),
 ('Preview storage','Static preview stores selected state in browser storage and explicitly does not persist marketplace actions to SQL.','`Program.cs`, `PreviewAssets/`, README.'),
])]
parts += ['','## Non-functional and security evidence','',md_table(['Concern','Evidence present','Unverified / limitation'],[
 ('Authentication','Cookie auth, role policies, account-status checks; Google OAuth adapter.','Production identity configuration, MFA and account recovery operations.'),
 ('Request integrity','Global MVC anti-forgery filter; selected endpoint-specific validation and tests.','No independent security audit.'),
 ('Secret management','User Secrets support and placeholder-only `appsettings.Local.example.json`.','Operator secret creation, rotation and deployment vault.'),
 ('Transport / headers','Production HTTPS/HSTS; no-sniff, frame and referrer headers; strict delivery-page CSP, no-store.','Effective production reverse-proxy headers/TLS settings.'),
 ('Personal data','AI conversation ownership, guest session scope, upload limits; password reset hash/expiry.','Retention schedule, privacy notice review, data-subject process.'),
 ('i18n / theme','`ThemeHeadTagHelper` restores browser preference; `lang` and `dir` are set for English/Arabic; light/dark/system mode.','Full translation completeness and RTL screen-reader QA.'),
 ('Responsive/accessibility','Responsive CSS and semantic forms exist.','No automated device/browser/accessibility audit output.'),
 ('Reliability','Provider request timeouts, rate limits, controlled errors, hosted delivery maintenance and transaction controls.','No uptime/load/backup/restore metrics.'),
 ('Caching','Delivery evidence routes set `Cache-Control: no-store`.','Other dynamic/private route cache policies need production review.'),
])]

parts += ['','## Test inventory','',f'Found **{len(test_rows)} xUnit test methods** across `{len(set(x[0] for x in test_rows))}` test classes. The last verified run executed 55 cases; all passed. The method-level inventory below is source-derived.','',md_table(['Test class','Attribute','Method','Source'],test_rows), '', 'Run command:', '', '```powershell', 'dotnet test .\\Tests\\StockMind.PasswordRecovery.Tests\\StockMind.PasswordRecovery.Tests.csproj --no-restore --output C:\\Temp\\StockMindTestOutput --logger "console;verbosity=normal"', '```', '', 'Separate-output build:', '', '```powershell', 'dotnet build .\\StockMind.csproj --no-restore --output C:\\Temp\\stockmind-compile-check', '```', '', 'No Playwright/browser E2E project, CI workflow, or manual QA record was found. Manual acceptance cases in the project report are Not run.']
parts += ['','## Configuration names (no values)','',md_table(['Configuration name','Purpose / source'],[
 ('`ConnectionStrings:StockMind`','SQL Server connection.'),
 ('`Authentication:Google:ClientId`, `Authentication:Google:ClientSecret`','Google external sign-in client.'),
 ('`PasswordRecovery:PublicOrigin`','Public reset-link origin.'),
 ('`Smtp:Host`, `Smtp:Port`, `Smtp:EnableSsl`, `Smtp:Username`, `Smtp:Password`, `Smtp:From`','SMTP sender configuration; no values copied.'),
 ('`PayPal:Environment`, `PayPal:ClientId`, `PayPal:ClientSecret`, `PayPal:Currency`, `PayPal:JODToUSDRate`','PayPal client and JOD-to-provider currency conversion.'),
 ('`JoPacc:BaseUrl` and configured provider credentials','JoPACC/sandbox service.'),
 ('`Ollama:BaseUrl`, model/config settings','Local seller AI; BaseUrl must be loopback HTTP.'),
 ('`CustomerAI:Enabled`, `CustomerAI:Gemini:*`, `CustomerAI:Nemotron:*`, `CustomerAI:Flux:*`, `CustomerAI:VisualSearch:*`, `CustomerAI:Security:*`','Customer chat, media, image generation, limits and provider selection.'),
 ('`GoogleAccountSchema:Prepare`','Development-only Google-account schema preparation.'),
 ('`SitePreview`','Selects static no-database preview pipeline.'),
])]
parts += ['','## Route and source references','',
 '- Controllers and request handlers: `Controllers/`.',
 '- View routes and pages: `Views/`; static mock/preview route content: `Views/Preview/` and `PreviewAssets/`.',
 '- Authentication, routing, rate limits, service configuration and headers: `Program.cs`.',
 '- Persistence context, models and migrations: `Data/StockMindDb.cs`, `Models/Database/`, `Migrations/`, `Database/`.',
 '- Purchase/forecast/AI/photo/payment services: `Services/`.',
 '- Automated tests: `Tests/StockMind.PasswordRecovery.Tests/`.',
 '- Setup and preview instructions: `README.md` and `appsettings.Local.example.json` (placeholder values only).',
 '- Current commit and history: `git log`; repository remote is recorded above.',
]
(WORK/'INVENTORY.md').write_text('\n'.join(parts)+'\n',encoding='utf-8')

evidence=[
 ('Project description, scope and roles','`README.md`; `StockMind.csproj`; controller/view tree.','Sections 1, 4'),
 ('Routes/pages and access','`Controllers/*.cs`; `Views/**/*.cshtml`; `Program.cs` default route and legacy alias map.','Section 2; Section 7; Appendix inventory'),
 ('User stories and functional requirements','`Controllers/`; `Views/`; `Models/`; corresponding test classes in `Tests/StockMind.PasswordRecovery.Tests/`.','Tables 2.2–2.4'),
 ('Architecture','`Program.cs`; `Controllers/`; `Services/`; `Data/StockMindDb.cs`; `Models/Database/`.','Figures 3.1–3.6'),
 ('Entity and field inventory','`Data/StockMindDb.cs`; `Models/Database/*.cs`; `Models/SellerMarketplace.cs`; `docs/_work/repo_scan.txt`.','Table 3.1 and `INVENTORY.md`'),
 ('Exact libraries/versions','`StockMind.csproj`; `Tests/StockMind.PasswordRecovery.Tests/StockMind.PasswordRecovery.Tests.csproj`; `.config/dotnet-tools.json`.','Table 4.1'),
 ('Module behavior and status','Relevant `Controllers/`, `Services/`, `Views/`, provider configuration in `Program.cs` and `appsettings.Local.example.json`.','Table 4.2'),
 ('Password reset controls','`Controllers/AccountController.cs`; `Models/Database/PasswordResetToken.cs`; `Tests/StockMind.PasswordRecovery.Tests/PasswordRecoveryIntegrationTests.cs`.','FR-03; TC-A11–A16'),
 ('Delivery OTP/signature evidence','`Controllers/DeliveryController.cs`; `Services/Delivery*`; `Models/Database/` delivery entities; `DeliveryTests.cs`.','FR-22; TC-A03–A07'),
 ('Whole-lot pricing','`Models/Database/Listing.cs`; `Models/Database/OrderItem.cs`; `CartController.cs`; `WholeLotPricingTests.cs`.','FR-05/10; Figure 3.2'),
 ('Purchase decisions and forecast','Purchase/forecast controller and service files; `PurchaseDecisionTests.cs`; `DemandForecastTests.cs`.','FR-14/15; TC-A08–A10 and TC-A20–A33'),
 ('Customer AI','`CustomerAIController.cs`; `CustomerAIService*.cs`; `CustomerAIProviders.cs`; `CustomerAIModels.cs`; `CustomerAssistantTests.cs`.','FR-17/18; Figure 3.5; TC-A01'),
 ('PayPal seller commission settlement','`SellerFinanceController.cs`; `PayPalPaymentService.cs`; `Models/Database/FinancialRecords.cs`; commission-payment migration.','FR-12/23; UC-06'),
 ('Store report and accounting','`StoreReportsController.cs`; `Data/CommissionAccountingService.cs`; financial model classes; `StoreReportTests.cs`.','FR-11/23/27; TC-A35'),
 ('Theme and language preferences','`TagHelpers/ThemeHeadTagHelper.cs`; theme/language scripts and styles under `wwwroot/`.','FR-25; Section 3.5'),
 ('Security and rate limits','`Program.cs`; role attributes in controllers; payment/email/photo services; security-specific tests.','Section 3.7; Section 5'),
 ('Test outcomes','Command output captured in `docs/_work/test-results.txt`; methods in test project; project build command.','Table 5.1 / 5.2'),
 ('Git history and contributor evidence','`git log`; `git status`; `git remote -v`.','Section 6; Section 4.5'),
 ('Provider/deployment unknowns','No production host or workflow found in checked repository; only placeholder example settings and local launch profiles.','Sections 1.6, 4.4, 7.1; `DOCUMENTATION_GAPS.md`'),
]
(WORK/'EVIDENCE_MAP.md').write_text('# Documentation evidence map\n\nEvery claim is based on repository artifacts listed below. Rows marked as unknown are explicitly not asserted as completed facts. Source locations are relative to the repository root.\n\n'+md_table(['Claim group','Primary evidence','Report location'],evidence)+'\n',encoding='utf-8')

gaps='''# Documentation gaps requiring team input

Only highlighted placeholders below require the project team. No secrets or actual passwords are requested.

## Cover and document ownership

- [TO BE CONFIRMED BY TEAM: official team name].
- [TO BE CONFIRMED BY TEAM: full names and contribution acknowledgements].
- [TO BE CONFIRMED BY TEAM: supervisor name].
- [TO BE CONFIRMED BY TEAM: academy and campus/location].
- [TO BE CONFIRMED BY TEAM: cohort number/name].
- [TO BE CONFIRMED BY TEAM: official submission date].
- [TO BE CONFIRMED BY TEAM: documentation owner].

## Evaluation and deployment

- [TO BE CONFIRMED BY TEAM: production or evaluator demo URL; state if no hosted environment exists].
- [TO BE CONFIRMED BY TEAM: hosting provider, runtime, database hosting, deployment workflow, and environment name].
- [TO BE CONFIRMED BY TEAM: database restore/migration sequence that is safe for the evaluator environment].
- [TO BE CONFIRMED BY TEAM: non-production admin, buyer, and seller demo account emails; deliver passwords separately through an approved private channel].

## Project process and feedback

- [TO BE CONFIRMED BY TEAM: actual user-feedback method, date, participant count, anonymized findings, and resulting changes, or state that no sessions were conducted].
- [TO BE CONFIRMED BY TEAM: sprint/iteration goals, dates, completed work, review outcomes, or confirm that no formal sprints were used].
- [TO BE CONFIRMED BY TEAM: verified team roles and contribution attribution; Git author names may be shared accounts].

## Required visual evidence

The running MVC app returned HTTP 200 locally for `/Market`, `/Account/Login`, `/home/index.html`, and `/home/about.html`, but browser automation/screenshot access was unavailable. Replace the explicitly labelled placeholders in Section 4.4 with real, privacy-safe captures and add PNG files under `docs/screenshots/`:

1. `/Market` public marketplace, light theme, synthetic products.
2. `/Cart` and `/Cart/Checkout`, synthetic buyer data, desktop and mobile, COD plus sandbox flow (no card/payment secrets visible).
3. `/Seller` and `/Seller/Edit`, seller dashboard and pending product before publication.
4. `/Admin/Products` and `/StoreReports`, admin product decision and selected-period report.
5. `/DemandForecast`, `/Delivery/Confirm`, and `/SellerFinance`, test data with the correct role; include one Arabic/RTL view and one dark-theme view if supported.
6. Capture paths in the team environment. Remove names, email addresses, real addresses, phone numbers, credentials, order references and payment identifiers before embedding.

## Manual test evidence

- The automated test project passed 55/55 cases. The 27 manual acceptance cases are intentionally `Not run`; the team should execute them with isolated role accounts, provider sandbox credentials and an approved database reset plan before final demo sign-off.
- No production latency, accessibility, responsive-browser matrix, forecast accuracy, model quality, backup/restore, or security assessment was present. Do not claim those results without evidence.

## Required reviewer sign-off

- Supervisor/reviewer score, notes, outcome and signature remain blank by design.
'''
(ROOT/'DOCUMENTATION_GAPS.md').write_text(gaps,encoding='utf-8')

shots='''# Screenshot evidence folder

`03-login.png` is present, but it shows only the page background and navigation; the login form is not visible, so it is not accepted as route evidence. The MVC app was reachable locally during documentation review, but browser screenshot automation was unavailable and no authenticated evaluator accounts were supplied. Section 4.4 contains labelled placeholders; the repository-root `DOCUMENTATION_GAPS.md` lists the routes and privacy rules for verified captures.

Save real PNG captures here using names `01-marketplace.png`, `02-cart-checkout.png`, `03-seller-listing.png`, `04-admin-approvals-report.png`, and `05-forecast-delivery-finance.png`. Use synthetic data and remove personal/payment identifiers. Do not use static preview screenshots as proof of database-backed transaction persistence.
'''
(ROOT/'docs'/'screenshots'/'README.md').write_text(shots,encoding='utf-8')

test='''Stock Mind verification evidence — 22 Dec 2026

Automated test command:
dotnet test .\Tests\StockMind.PasswordRecovery.Tests\StockMind.PasswordRecovery.Tests.csproj --no-restore --output C:\Temp\StockMindTestOutput --logger "console;verbosity=normal"

Result: Test run successful. Passed: 55. Failed: 0. Skipped: 0. Duration: 26.87 seconds (reported by the test host). Test runtime: .NET 10.0.16. The project contains 36 xUnit test methods; theory rows expand into multiple test cases.

Build command:
dotnet build .\StockMind.csproj --no-restore --output C:\Temp\stockmind-compile-check

Result: Build succeeded. 0 warnings. 0 errors. Output was directed to a separate directory because the running Visual Studio app can hold the standard bin output files.

Known output notes: test logs include expected protected trigger-update failures exercised by delivery security tests. The build/test output also includes existing warnings about a `database` parameter name in `SellerListingDraft` (MVC1004), TestServer request-body size limit support, and EF Core multiple-collection include behavior; none failed the test or build summary. No provider sandbox payment, SMTP message, browser UI test, or manual role test was executed in this run.
'''
(WORK/'test-results.txt').write_text(test,encoding='utf-8')
print(f'wrote inventory with {len(dbsets)} DbSets, {len(actions)} controller action declarations, {len(view_files)} MVC views, {len(preview)} preview pages, {len(test_rows)} xUnit methods')
