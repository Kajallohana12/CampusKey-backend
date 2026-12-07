namespace CampusKey.Application.Cards;

/// <summary>
/// Configuration for CampusKey digital ID cards and public verification links.
/// Bound from the single <c>VERIFY_BASE_URL</c> configuration key (environment
/// variable overrides appsettings.json; defaults to http://localhost:5173).
/// </summary>
public sealed class CardOptions
{
    public const string VerifyBaseUrlKey = "VERIFY_BASE_URL";
    public const string DefaultVerifyBaseUrl = "http://localhost:5173";

    public string VerifyBaseUrl { get; set; } = DefaultVerifyBaseUrl;

    public string NormalizedVerifyBaseUrl =>
        string.IsNullOrWhiteSpace(VerifyBaseUrl)
            ? DefaultVerifyBaseUrl
            : VerifyBaseUrl.Trim().TrimEnd('/');
}
