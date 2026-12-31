using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace Insait_Access;

/// <summary>
/// Holds the active API key loaded from the API_KEY environment variable or generated at startup.
/// Never writes the key value to logs.
/// </summary>
public sealed class ApiKeyProvider
{
    public const string SchemeName = "ApiKey";
    public const string HeaderName = "X-API-Key";
    public const string EnvironmentVariableName = "API_KEY";

    private readonly byte[] _expectedKeySha256;

    public string ApiKey { get; }
    public bool IsGenerated { get; }

    public ApiKeyProvider()
    {
        var envKey = Environment.GetEnvironmentVariable(EnvironmentVariableName);
        if (!string.IsNullOrWhiteSpace(envKey))
        {
            ApiKey = envKey.Trim();
            IsGenerated = false;
        }
        else
        {
            ApiKey = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
            IsGenerated = true;
        }

        var keyBytes = Encoding.UTF8.GetBytes(ApiKey);
        try
        {
            _expectedKeySha256 = SHA256.HashData(keyBytes);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(keyBytes);
        }
    }

    /// <summary>
    /// Validates a candidate API key in constant time using SHA-256 and FixedTimeEquals.
    /// </summary>
    public bool IsValid(string? candidateKey)
    {
        if (string.IsNullOrWhiteSpace(candidateKey))
        {
            return false;
        }

        var candidateBytes = Encoding.UTF8.GetBytes(candidateKey.Trim());
        Span<byte> candidateSha256 = stackalloc byte[32];

        try
        {
            SHA256.HashData(candidateBytes, candidateSha256);
            return CryptographicOperations.FixedTimeEquals(candidateSha256, _expectedKeySha256);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(candidateBytes);
            CryptographicOperations.ZeroMemory(candidateSha256);
        }
    }
}

/// <summary>
/// ASP.NET Core AuthenticationHandler that authenticates requests using the X-API-Key header.
/// </summary>
public sealed class ApiKeyAuthenticationHandler : AuthenticationHandler<AuthenticationSchemeOptions>
{
    private readonly ApiKeyProvider _apiKeyProvider;

    public ApiKeyAuthenticationHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder,
        ApiKeyProvider apiKeyProvider)
        : base(options, logger, encoder)
    {
        _apiKeyProvider = apiKeyProvider;
    }

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.TryGetValue(ApiKeyProvider.HeaderName, out var headerValues) ||
            headerValues.Count == 0)
        {
            return Task.FromResult(AuthenticateResult.Fail($"Missing {ApiKeyProvider.HeaderName} header."));
        }

        var providedKey = headerValues[0];
        if (!_apiKeyProvider.IsValid(providedKey))
        {
            return Task.FromResult(AuthenticateResult.Fail("Invalid API key."));
        }

        Claim[] claims =
        [
            new(ClaimTypes.NameIdentifier, "api-key-client"),
            new(ClaimTypes.Name, "ApiKeyClient")
        ];

        var identity = new ClaimsIdentity(claims, Scheme.Name);
        var principal = new ClaimsPrincipal(identity);
        var ticket = new AuthenticationTicket(principal, Scheme.Name);

        return Task.FromResult(AuthenticateResult.Success(ticket));
    }

    protected override async Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        Response.StatusCode = StatusCodes.Status401Unauthorized;
        Response.ContentType = "application/json; charset=utf-8";
        Response.Headers.WWWAuthenticate = $"{ApiKeyProvider.SchemeName} realm=\"Insait Access\", header=\"{ApiKeyProvider.HeaderName}\"";

        var error = new ErrorResponse($"Unauthorized. Provide a valid API key in the '{ApiKeyProvider.HeaderName}' header.");
        await JsonSerializer.SerializeAsync(
            Response.Body,
            error,
            AppJsonSerializerContext.Default.ErrorResponse,
            Context.RequestAborted);
    }
}
