# Documentation gaps requiring team input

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
