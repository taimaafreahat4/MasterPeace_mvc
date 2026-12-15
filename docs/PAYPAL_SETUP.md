# PayPal setup

Stock Mind uses PayPal Orders v2 for marketplace cart checkout and the Premium
subscription checkout. The server creates the order and captures it after the
PayPal button approves it; the browser never receives the client secret.

## 1. Create credentials

1. Open the [PayPal Developer Dashboard](https://developer.paypal.com/dashboard/).
2. Create a REST app in **Sandbox** while testing and copy its **Client ID** and
   **Secret**. Use a separate Live app only when the site is ready for real
   payments.
3. Configure them with user-secrets or environment variables. Do not commit
   the secret or put it in a Razor view:

```powershell
dotnet user-secrets set "PayPal:Environment" "Sandbox"
dotnet user-secrets set "PayPal:ClientId" "your-sandbox-client-id"
dotnet user-secrets set "PayPal:ClientSecret" "your-sandbox-client-secret"
dotnet user-secrets set "PayPal:Currency" "USD"
dotnet user-secrets set "PayPal:JODToUSDRate" "1.41"
```

Equivalent environment variables are `PayPal__Environment`,
`PayPal__ClientId`, `PayPal__ClientSecret`, `PayPal__Currency`, and
`PayPal__JODToUSDRate`.

## 2. Test the checkout

Run the site, open the cart checkout or Seller → Plans, choose **Pay with
PayPal**, and submit the details. The PayPal button appears only when both
credentials exist. Use
the PayPal Sandbox buyer account from the Developer Dashboard, not the seller
account, to approve the payment.

After approval, Stock Mind captures the order on the server and checks the
PayPal status, amount, and currency before marking the subscription active.
Closing or cancelling the PayPal window does not activate Premium.

The site stores Premium prices in JOD. PayPal does not list JOD as a direct
PayPal payment currency, so the checkout sends the equivalent USD amount. Set
`PayPal:JODToUSDRate` to the rate you want to use (including any policy for
rounding and conversion fees). The JOD price remains the source of truth in
Stock Mind, and the server verifies the converted PayPal amount before
activating Premium. If you price a plan in another currency, add a matching
`PayPal:<PLAN_CURRENCY>ToUSDRate` setting.

## 3. Going live

Set `PayPal:Environment` to `Live` and supply the Live app credentials only
after HTTPS, the PayPal business account, and the production return/origin
settings are ready. Never reuse a Sandbox secret in production.
