using System.Threading;
using System.Threading.Tasks;

namespace MarkupToPlain.GoogleWorkspace.Authentication;

/// <summary>Persists Google Workspace OAuth credentials outside repositories in OS-restricted user storage.</summary>
public interface IGoogleCredentialStore
{
    /// <summary>Loads stored credentials, or <see langword="null"/> if not authenticated.</summary>
    Task<GoogleAuthenticationResult?> LoadAsync(CancellationToken cancellationToken = default);

    /// <summary>Saves updated credentials securely.</summary>
    Task SaveAsync(GoogleAuthenticationResult credential, CancellationToken cancellationToken = default);

    /// <summary>Clears stored credentials.</summary>
    Task ClearAsync(CancellationToken cancellationToken = default);
}
