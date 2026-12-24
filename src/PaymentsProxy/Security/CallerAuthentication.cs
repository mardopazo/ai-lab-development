using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using PaymentsProxy.Payments;

namespace PaymentsProxy.Security;

/// <summary>
/// Every request needs a signed JWT. This API only validates tokens: an identity server issues them,
/// or <c>dotnet user-jwts</c> during development. The issuer, audience and keys come from the
/// <c>Authentication:Schemes:Bearer</c> configuration. Without them every token is rejected.
/// </summary>
public static class CallerAuthentication
{
    public const string ReadPolicy = "payments:read";
    public const string WritePolicy = "payments:write";
    private const string ClientClaim = "sub";

    public static IServiceCollection AddCallerAuthentication(this IServiceCollection services)
    {
        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(o =>
            {
                o.MapInboundClaims = false; // Keeps "sub" and "scope" with their own names.
                o.TokenValidationParameters.ClockSkew = TimeSpan.FromSeconds(30); // The default accepts expired tokens for 5 minutes.
            });

        services.AddAuthorizationBuilder()
            .AddPolicy(ReadPolicy, p => p.RequireClientWithScope(ReadPolicy))
            .AddPolicy(WritePolicy, p => p.RequireClientWithScope(WritePolicy))
            // Also for paths that do not exist and for endpoints added later without a policy.
            .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());

        services.AddProblemDetails(o => o.CustomizeProblemDetails = context =>
        {
            var (code, detail) = context.ProblemDetails.Status switch
            {
                StatusCodes.Status401Unauthorized => ("unauthorized", "Send a valid token in the Authorization header."),
                StatusCodes.Status403Forbidden => ("forbidden", "The token does not have the scope this operation needs."),
                _ => (null, null),
            };
            if (code is not null)
            {
                context.ProblemDetails.Detail = detail;
                context.ProblemDetails.Extensions["code"] = code;
                context.HttpContext.SetErrorCode(code);
            }
        });
        return services;
    }

    /// <summary>The client that sent the request, once a policy has let it in.</summary>
    public static string ClientId(this HttpContext context) =>
        context.User.FindFirst(ClientClaim)?.Value ?? throw new InvalidOperationException("The endpoint has no client policy.");

    /// <summary>The client for the log. An issuer may put an email there, so only plain identifiers are written.</summary>
    public static string ClientForLog(this HttpContext context) =>
        context.User.FindFirst(ClientClaim)?.Value is not { } id ? "-"
        : id.Length <= 64 && id.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.') ? id
        : "(hidden)";

    private static void RequireClientWithScope(this AuthorizationPolicyBuilder policy, string scope) => policy
        .RequireAuthenticatedUser()
        .RequireAssertion(context => !string.IsNullOrWhiteSpace(context.User.FindFirst(ClientClaim)?.Value))
        // Some issuers send one claim for each scope, others a single one separated by spaces.
        .RequireAssertion(context => context.User.FindAll("scope").Any(c => c.Value.Split(' ').Contains(scope)));
}
