using Azure.Core;
using Azure.Identity;

namespace TransitionZero.Api.Services;

public sealed record AzureMapsAccessToken(string AccessToken, DateTimeOffset ExpiresOnUtc, string ClientId);

public sealed class AzureMapsTokenService(DefaultAzureCredential credential, IConfiguration configuration)
{
    private static readonly TokenRequestContext TokenRequest = new(["https://atlas.microsoft.com/.default"]);
    private static readonly TimeSpan RefreshWindow = TimeSpan.FromMinutes(5);
    private readonly SemaphoreSlim refreshLock = new(1, 1);
    private AccessToken? cachedToken;

    public string? ClientId => configuration["AzureMaps:ClientId"]?.Trim() is { Length: > 0 } value ? value : null;

    public async Task<AzureMapsAccessToken> GetTokenAsync(CancellationToken cancellationToken)
    {
        var clientId = ClientId ?? throw new InvalidOperationException("AzureMaps:ClientId must be configured.");
        if (cachedToken is { } current && current.ExpiresOn > DateTimeOffset.UtcNow.Add(RefreshWindow))
            return ToResponse(current, clientId);

        await refreshLock.WaitAsync(cancellationToken);
        try
        {
            if (cachedToken is { } refreshed && refreshed.ExpiresOn > DateTimeOffset.UtcNow.Add(RefreshWindow))
                return ToResponse(refreshed, clientId);

            var token = await credential.GetTokenAsync(TokenRequest, cancellationToken);
            cachedToken = token;
            return ToResponse(token, clientId);
        }
        finally
        {
            refreshLock.Release();
        }
    }

    private static AzureMapsAccessToken ToResponse(AccessToken token, string clientId) =>
        new(token.Token, token.ExpiresOn, clientId);
}
