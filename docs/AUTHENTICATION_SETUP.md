# Stock Mind authentication setup

The application is ASP.NET Core MVC. The authentication flow is intentionally
server-side: Google OAuth is handled by ASP.NET, so a Google client secret is
never sent to the browser and there is no `/api/config` endpoint that exposes it.

## Google sign-in

1. Open Google Cloud Console and create/select a project.
2. Configure the OAuth consent screen. Add the email and profile scopes and add
   test users while the app is in testing mode.
3. Create **Credentials → OAuth client ID → Web application**.
4. Add the callback URL for this app. Use the exact profile you run:
   `https://localhost:7186/signin-google` for the HTTPS profile, or
   `http://localhost:5299/signin-google` for the Development SQL Server profile.
   For a local HTTP-only run, keep the app in Development; production must use
   HTTPS.
5. Store the values outside source control:

   ```text
   Authentication__Google__ClientId=your-client-id.apps.googleusercontent.com
   Authentication__Google__ClientSecret=your-client-secret
   PasswordRecovery__PublicOrigin=https://your-public-host.example
   ```

   Environment variables use double underscores because ASP.NET maps them to
   configuration sections. User Secrets are also supported:

   ```powershell
   dotnet user-secrets set "Authentication:Google:ClientId" "..."
   dotnet user-secrets set "Authentication:Google:ClientSecret" "..."
   ```

   `appsettings.Local.example.json` is a copyable, placeholder-only template
   for local development. Do not commit a populated copy.

New Google users must choose Buyer or Seller and complete their profile. Google
cannot create or select an Admin account, and an existing account role is never
changed by Google sign-in.

## Password recovery email

For Gmail, enable 2-Step Verification, create a **Google App Password** for
Mail, then configure:

```text
Smtp__Host=smtp.gmail.com
Smtp__Port=587
Smtp__EnableSsl=true
Smtp__Username=sender@gmail.com
Smtp__Password=the-16-character-app-password
Smtp__From=sender@gmail.com
```

Set `PasswordRecovery__PublicOrigin` to the exact HTTPS origin users open. The
forgot-password response is intentionally identical for existing and unknown
emails. Reset links expire after 30 minutes, older links are invalidated when a
new one is issued, and the database stores only a SHA-256 token digest.

In Development, if SMTP is not configured, set
`PasswordRecovery__AllowConsoleFallback=true` (already enabled in
`appsettings.Development.json`). The reset URL is written to the server console
for local testing only; it is never shown in the browser. Disable this fallback
in production.

## Database migration

Apply the new password-reset token table before using the flow:

```powershell
dotnet ef database update
```

The `PasswordResetTokens` table contains a user foreign key, a unique binary
`TokenHash`, expiry/creation timestamps, and a nullable `UsedAt` marker.

## Routes and behaviour

| Route | Purpose |
| --- | --- |
| `POST /GoogleAccount/Start` | Starts Google OAuth (CSRF protected and rate limited) |
| `GET/POST /GoogleAccount/Complete` | Verifies the Google profile and completes role selection |
| `GET/POST /Account/ForgotPassword` | Generic anti-enumeration recovery request |
| `GET/POST /Account/ResetPassword` | Validates and consumes a single-use reset token |
| `POST /Account/Login` | Password login; legacy plaintext demo passwords are upgraded on first successful login |

All state-changing MVC actions use the global antiforgery filter. Account and
OAuth endpoints use the `account` fixed-window rate-limit policy (20 requests
per minute per client IP). Session cookies are HttpOnly and SameSite=Lax; a
password update changes the password fingerprint, which rejects all existing
Stock Mind login cookies.
