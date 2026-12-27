# Evidence guide

The 67 rows in test-results.csv come from the current TRX run. Names include theory arguments and map to the test project. The review ran dotnet test with a separate output directory, restore disabled and application host generation disabled.

Figures 3.1 to 3.8 use architecture, purchase-flow, use-cases, auth-sequence, purchase-sequence, ai-flow, data-model and navigation respectively. Use the Mermaid files for the editable process definitions. The supplied draw.py script produces the component, role, purchase and database views on Windows with Pillow. It uses the fonts in the Windows Fonts folder. The sequence diagrams and navigation view include Mermaid source and rendered PNG.

Figures 4.1 to 4.5 correspond to market, results, cart, review and quote screenshots. Figure 4.6 is a current purchase-decision flow diagram, not a historical result screenshot. It shows that store inventory does not participate in the recommendation and Gemini only paraphrases the calculated reason.

Evidence paths relative to the MVC project
- Sessions and roles: Program.cs, Controllers/AccountController.cs, Controllers/CustomerAIController.cs
- Market and bundle: Controllers/MarketController.cs, Controllers/SurplusController.cs, Views/Market/_OfferPhotos.cshtml, Data/SellerBundleStock.cs
- Analysis: Services/PurchaseDecisionEngine.cs, Services/PurchaseQuoteCalculator.cs, Services/DemandForecastService.cs, Services/LocalSellerAIService.cs
- Commerce: Data/Commerce.cs, Controllers/CartController.cs, Controllers/DeliveryController.cs, Data/CommissionAccountingService.cs, Controllers/SellerFinanceController.cs
- Test methods: Tests/StockMind.PasswordRecovery.Tests
