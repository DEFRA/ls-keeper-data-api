using KeeperData.Api.Utils;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;

namespace KeeperData.Api.Setup;

public static class InvitationAuthentication
{
    public const string Scheme = "InvitationRecipient";
    public const string TokenHeader = "X-Defra-Id-Token";

    public static void AddInvitationAuthentication(this IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
    {
        var discovery = configuration["InvitationIdentity:DiscoveryUrl"];
        var clientId = configuration["InvitationIdentity:ClientId"];
        // Existing API clients remain usable before this optional feature is configured.
        if (string.IsNullOrWhiteSpace(discovery) && string.IsNullOrWhiteSpace(clientId))
            return;

        if (string.IsNullOrWhiteSpace(clientId) || !Uri.TryCreate(discovery, UriKind.Absolute, out var uri)
            || (uri.Scheme != "https" && !(environment.IsDevelopment() && uri.Scheme == "http" && (uri.IsLoopback || (!string.IsNullOrEmpty(uri.Host) && !uri.Host.Contains('.')))))
            || !string.IsNullOrEmpty(uri.UserInfo))
            throw new InvalidOperationException("InvitationIdentity requires a client id and HTTPS discovery URL (HTTP loopback or single-label container hostnames are development-only).");

        services.AddAuthentication().AddJwtBearer(Scheme, options =>
        {
            options.MetadataAddress = discovery;
            options.RequireHttpsMetadata = !environment.IsDevelopment();
            options.Audience = clientId;
            options.MapInboundClaims = false;
            options.SaveToken = false;
            options.IncludeErrorDetails = false;
            options.BackchannelHttpHandler = new ProxyHttpMessageHandler();
            options.TokenValidationParameters = new TokenValidationParameters
            {
                ValidateIssuer = true,
                ValidateAudience = true,
                ValidAudience = clientId,
                ValidateLifetime = true,
                RequireExpirationTime = true,
                RequireSignedTokens = true,
                ValidateIssuerSigningKey = true,
                ValidAlgorithms = [SecurityAlgorithms.RsaSha256],
                ClockSkew = TimeSpan.FromSeconds(30)
            };
            options.Events = new JwtBearerEvents
            {
                OnMessageReceived = context =>
                {
                    var tokens = context.Request.Headers[TokenHeader];
                    if (tokens.Count == 1 && !string.IsNullOrWhiteSpace(tokens[0]))
                        context.Token = tokens[0];
                    else
                        context.NoResult();
                    return Task.CompletedTask;
                }
            };
        });
    }
}