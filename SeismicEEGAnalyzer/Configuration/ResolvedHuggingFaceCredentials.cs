namespace SeismicEEGAnalyzer.Configuration;

/// <summary>
/// Holds the resolved Hugging Face token used for all API calls in a run.
/// </summary>
public sealed class ResolvedHuggingFaceCredentials
{
    /// <summary>
    /// Initializes credentials with the validated token.
    /// </summary>
    /// <param name="token">Bearer token.</param>
    /// <param name="hubUsername">Verified Hub username.</param>
    public ResolvedHuggingFaceCredentials(string token, string hubUsername)
    {
        Token = token;
        HubUsername = hubUsername;
    }

    /// <summary>Validated API token.</summary>
    public string Token { get; }

    /// <summary>Hugging Face account name from whoami validation.</summary>
    public string HubUsername { get; }
}
