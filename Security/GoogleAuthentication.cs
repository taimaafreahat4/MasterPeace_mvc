using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.OAuth;

namespace StockMind.Security;

public static class GoogleAuthentication
{
    public const string Scheme = "StockMind.Google";
    public const string ExternalCookie = "StockMind.Google.Pending";
    public const string VerifiedEmail = "stockmind:google-email-verified";
    public const string HostedDomain = "stockmind:google-hosted-domain";

    public static bool IsConfigured(IConfiguration config) =>
        !string.IsNullOrWhiteSpace(config["Authentication:Google:ClientId"])
        && !string.IsNullOrWhiteSpace(config["Authentication:Google:ClientSecret"]);

    public static void AddStockMindGoogle(this AuthenticationBuilder auth, IConfiguration config)
    {
        if (!IsConfigured(config)) return;
        auth.AddCookie(ExternalCookie, options =>
        {
            options.Cookie.Name = ExternalCookie;
            options.Cookie.HttpOnly = true;
            options.Cookie.SameSite = SameSiteMode.Lax;
            options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
            options.ExpireTimeSpan = TimeSpan.FromMinutes(10);
            options.SlidingExpiration = false;
        });

        auth.AddOAuth(Scheme, "Google", options =>
        {
            options.SignInScheme = ExternalCookie;
            options.ClientId = config["Authentication:Google:ClientId"]!.Trim();
            options.ClientSecret = config["Authentication:Google:ClientSecret"]!.Trim();
            options.CallbackPath = "/signin-google";
            options.AuthorizationEndpoint = "https://accounts.google.com/o/oauth2/v2/auth";
            options.TokenEndpoint = "https://oauth2.googleapis.com/token";
            options.UserInformationEndpoint = "https://openidconnect.googleapis.com/v1/userinfo";
            options.UsePkce = true;
            options.CorrelationCookie.SameSite = SameSiteMode.Lax;
            options.CorrelationCookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
            options.Scope.Add("openid");
            options.Scope.Add("email");
            options.Scope.Add("profile");
            options.ClaimActions.MapJsonKey(ClaimTypes.NameIdentifier, "sub");
            options.ClaimActions.MapJsonKey(ClaimTypes.Email, "email");
            options.ClaimActions.MapJsonKey(ClaimTypes.Name, "name");
            options.ClaimActions.MapJsonKey(VerifiedEmail, "email_verified", ClaimValueTypes.Boolean);
            options.ClaimActions.MapJsonKey(HostedDomain, "hd");
            options.Events.OnCreatingTicket = async context =>
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, context.Options.UserInformationEndpoint);
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", context.AccessToken);
                using var response = await context.Backchannel.SendAsync(request, context.HttpContext.RequestAborted);
                if (!response.IsSuccessStatusCode)
                    throw new AuthenticationFailureException("Google account information was unavailable.");
                await using var body = await response.Content.ReadAsStreamAsync(context.HttpContext.RequestAborted);
                using var profile = await JsonDocument.ParseAsync(body, cancellationToken: context.HttpContext.RequestAborted);
                context.RunClaimActions(profile.RootElement);
            };
            options.Events.OnRemoteFailure = context =>
            {
                context.HandleResponse();
                context.Response.Redirect(context.Request.PathBase.Add("/Account/Login") + "?notice=google-failed");
                return Task.CompletedTask;
            };
        });
    }
}
