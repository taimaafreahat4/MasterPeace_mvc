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

Choose Buyer or Seller before starting Google sign-in. A new Google account
keeps that selection while the user completes their profile. For an existing
account, the selected role must match the role already stored in Stock Mind;
Google sign-in cannot change account roles or create an Admin account.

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

For local development, set these values on the Stock Mind project with
`dotnet user-secrets set "Smtp:Key" "value" --project .\StockMind.csproj`.
Use the keys `Smtp:Host`, `Smtp:Port`, `Smtp:EnableSsl`, `Smtp:Username`,
`Smtp:Password`, and `Smtp:From`; replace the password placeholder in the
terminal with the real App Password. Never put it in source control or send it
in chat. One sender account serves reset emails for every account. No admin
login or per-user mail configuration is required.

Set `PasswordRecovery__PublicOrigin` to the exact HTTPS origin users open. The
application never derives a reset-link host from the request's `Host` header.
Local Development uses the fixed loopback origins for the standard Visual
Studio profiles (`http://localhost:5299` and `https://localhost:7186`); set the
explicit origin if you use another local port. Production requires an explicit
HTTPS origin.

The forgot-password response is intentionally the same for existing and
unknown addresses. Reset links expire after 30 minutes, previous unused links
are invalidated when a new one is issued, and the database stores only a
SHA-256 token digest. If delivery settings are missing or the SMTP check fails,
the application records a configuration/delivery reason in its server logs;
it does not print or return a reset link or token.

Check SMTP authentication without sending a message:

```powershell
dotnet run --project .\StockMind.csproj --launch-profile "Database (SQL Server)" -- check-email
```

Send a separate test message to the configured sender address (this does not
send a reset link):

```powershell
dotnet run --project .\StockMind.csproj --launch-profile "Database (SQL Server)" -- send-test-email
```

## Database migration

The migrations add the password-reset-token table and an index that permits at
most one unused token per account. Apply migrations only after checking that
`ConnectionStrings:StockMind` points to the intended local/test database. Do
not use a production connection for a test run.

For the local SQL Server database profile:

```powershell
dotnet ef database update
```

The `PasswordResetTokens` table contains a user foreign key, a unique binary
`TokenHash`, expiry/creation timestamps, and a nullable `UsedAt` marker. The
test project creates a unique LocalDB database for each test and drops it after
the run; it does not run migrations against the application's configured
database.

## Routes and behaviour

| Route | Purpose |
| --- | --- |
| `POST /GoogleAccount/Start` | Starts Google OAuth (CSRF protected and rate limited) |
| `GET/POST /GoogleAccount/Complete` | Verifies the Google profile and completes role selection |
| `GET/POST /Account/ForgotPassword` | Generic anti-enumeration recovery request |
| `GET/POST /Account/ResetPassword` | Validates and consumes a single-use reset token |
| `POST /Account/Login` | Password login; legacy plaintext demo passwords are upgraded on first successful login |

All state-changing MVC actions use the global antiforgery filter. Password
reset request, link verification, and submission use the `account` fixed-window
rate-limit policy (20 requests per minute per client IP). Session cookies are
HttpOnly and SameSite=Lax; a password update changes the password fingerprint,
which rejects all existing Stock Mind login cookies.

Run the isolated request/reset-flow tests with:

```powershell
dotnet test .\Tests\StockMind.PasswordRecovery.Tests\StockMind.PasswordRecovery.Tests.csproj
```
