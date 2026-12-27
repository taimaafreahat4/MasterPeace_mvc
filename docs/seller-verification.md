# Seller verification

## Where to find it

- Seller registration: `/Account/Register?seller=true`.
- Documents are uploaded directly in the registration form when **Seller** is selected.
- Registration receipt, review status and corrections: `/Account/SellerApplication`, outside the signed-in website.
- Administrator review queue: `/AdminVerification` (also in the administrator sidebar).
- Existing seller list: `/Admin/Sellers` → **Review documents**.

Seller account creation and its initial documents are saved atomically. Missing or invalid documents prevent seller registration. The same requirement applies to Google account completion. Buyer registration needs no business documents.

Unapproved sellers receive only a separate, private application-status cookie with no site role. They do not receive the website's sign-in cookie. Local and Google sign-in return them to the application receipt until approval. Direct links, including public pages in that application session, are redirected to the receipt. Existing site sessions also lose access if a seller is no longer approved. After approval, the applicant signs in normally. Authentication pages, password recovery, logout, private application documents and status remain available while waiting.

## Required documents

Business registration and applicant identity are required. Representatives must also supply authorization. An activity license is required when the applicant declares that their activity needs one. A goods invoice is optional supporting evidence. Administrators must check whether the declared business details and licensing are appropriate before approval.

PDF, JPEG and PNG files are accepted, up to 5 MB each. The server checks file contents and size, generates download filenames, and stores documents in private database tables, not public asset folders. Only the owning seller and administrators can download them; downloads are not cached and are audited.

## Review lifecycle

`submitted` → `approved`, `changes_requested`, or `rejected`.

Approval requires the administrator's registration and identity checks, plus authorization and licensing checks when applicable. Changes and rejection require a message. Resubmission creates a new request with a complete document set; previous decisions remain available. Concurrent submissions and stale review decisions cannot overwrite the latest decision. The old direct approval action redirects to document review.

This is a manual review workflow, not an automated government identity or registry integration. Existing approved sellers retain their approval.

## Database and checks

Migration: `20261227120000_AddSellerVerification`. Development startup prepares these two additive tables idempotently. For other environments, apply the migration before enabling the feature. No existing seller approval or inventory is reset.

The focused integration tests use disposable SQL Server LocalDB databases and fake email delivery:

```powershell
dotnet test Tests/StockMind.SellerVerification.Tests/StockMind.SellerVerification.Tests.csproj
```

They cover registration with documents, buyer registration, Google seller completion, site access before and after approval, withdrawn approval on an existing session, required and conditional uploads, unauthorized downloads, legacy approval bypass prevention, corrections, resubmission, audit records, notifications, file validation and repeated schema preparation.
