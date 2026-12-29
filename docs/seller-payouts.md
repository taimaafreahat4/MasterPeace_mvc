# Monthly seller payouts

Admin: Financial reports → Seller payouts (`/SellerPayouts`).
Seller: Financial report → My payouts (`/SellerPayouts/Mine`).

Admin can open **Daily test · Sandbox** on `/SellerPayouts/Daily`, choose a calendar day and review each seller’s verified paid marketplace sales for that day. The displayed transfer is 70% of that day’s JOD seller earnings; the platform’s 30% is retained. Daily tests are blocked unless both the payout record and current PayPal configuration are Sandbox. They are separate from the monthly statement and are not available as Live payouts. AI subscriptions, cash orders and unverified receipts are excluded. Each seller can have one daily test record per day and environment.

1. Buyer checkout funds go to the platform's configured PayPal merchant. AI subscriptions are separate platform income.
2. Existing accounting closes the preceding month. In-progress months cannot be paid.
3. Admin reviews one closed statement. The seller receives its recorded 70% earnings; the platform retains its 30% commission. AI subscription payments are excluded.
4. Review freezes the JOD balance, conversion, recipient's verified registered email and Sandbox/Live environment. The recipient must use that email for PayPal.
5. Admin confirms the details and explicitly sends the payout. No automatic financial transfers run at month end.
6. Check PayPal status. Only a matching individual item with SUCCESS is paid. PENDING/UNCLAIMED remain outstanding. Returned/reversed transfers are no longer shown as paid after refresh.

## Enable

Use the admin **Connect payout database** button on the payout setup page to apply the approved pending migration chain through `20261228063734_AddDailySandboxPayouts` using this site's SQL Server connection. The code stops if any other pending migration is found. The chain includes: (1) a password-reset cleanup that marks older duplicate unused reset links as used and adds a one-active-link index, (2) the bundle-reservation audit constraint, (3) the seller-verification schema, and (4) payout, receipt and daily Sandbox test schema. It does not call PayPal or send money. Review this exact migration chain before using the button on another database.

```powershell
dotnet ef database update --configuration PayoutBuild
```

The payout migrations add payout records and indexes plus daily-test snapshot columns. They do not rewrite historical statements or receipts.

Configure server settings (credentials belong in user secrets or deployment secrets):

```json
{
  "PayPal": {
    "PayoutsEnabled": true,
    "Environment": "Sandbox",
    "Currency": "USD",
    "JODToUSDRate": 1.41
  }
}
```

The rate above is an illustrative configuration value, not a verified current exchange rate. Set the actual agreed accounting conversion. Provider fees are paid separately by the platform.
Keep the existing ClientId/ClientSecret configured. PayPal must grant Payouts access to the merchant account. Test with Sandbox accounts; use approved Live credentials and adequate balance before real payouts. Sandbox records and Live records are separate and Sandbox does not count as real money paid.

## Reconciliation and duplicate prevention

There is one persistent record per statement and environment. A transaction and shared commerce lock commit Submitting before the external request. The same payout ID is the provider's sender_batch_id/request ID. Unknown outcomes never enable another send, including beyond PayPal's duplicate-detection window.

If the response or database save is lost, find the original batch in the merchant PayPal account using `sm-{record ID without hyphens}`. Enter its batch ID on the transfer page and use Verify original transfer. Recipient, amount, currency and sender_item_id must all match. This does not initiate payment.

Cash-on-delivery, manual/unverified buyer receipts, negative refund balances and statements with historical commission receipts require accounting reconciliation and are blocked. No historical cash balance is automatically assumed to be held by the platform. The old seller-to-platform commission create/capture endpoints return HTTP 410. Historical receipts remain available for audit.

No live payout is executed by builds, migrations or automated tests. Eight HTTP adapter tests use fake responses only. Database integration tests require working SQL Server/LocalDB access. Admin must refresh provider status to see updates; automatic webhook processing is not included.

PayPal reference: https://developer.paypal.com/api/payouts

## Seller receipt delivery

Apply the additional AddSellerPayoutReceipts migration as well. A verified SUCCESS item with a provider item ID and confirmation time enables a private PDF at `/SellerPayouts/Receipt/{id}`. Only the payout's seller or an admin can download it. Sandbox PDFs are watermarked and never trigger real receipt emails.

A worker checks confirmed Live payouts every minute. It records one notification per payout and sends the PDF attachment to the frozen, verified PayPal recipient email using the existing SMTP configuration. The seller finds the download in My payouts and the notification inbox. Admin sees the receipt email state on the transfer detail page.

Email state is persisted before SMTP submission. Missing SMTP configuration leaves delivery pending until configured. An ambiguous send or a crash after submission is never automatically resent, avoiding duplicate email. Admin should reconcile Unknown/Sending delivery states with the mail provider. SMTP acceptance does not guarantee inbox placement. No receipt email is generated for Pending, Unclaimed, Failed or Returned transfers.
