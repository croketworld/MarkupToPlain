using System;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace MarkupToPlain.GoogleWorkspace.Authentication;

/// <summary>File-based OS-scoped credential store located in the user's local application data directory.</summary>
public sealed class GoogleCredentialStore : IGoogleCredentialStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = false,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly string _credentialFilePath;

    /// <summary>Initializes a new <see cref="GoogleCredentialStore"/> at the specified or default user path.</summary>
    public GoogleCredentialStore(string? credentialFilePath = null)
    {
        _credentialFilePath = string.IsNullOrWhiteSpace(credentialFilePath)
            ? ResolveDefaultCredentialPath()
            : Path.GetFullPath(credentialFilePath);
    }

    private static string ResolveDefaultCredentialPath()
    {
        var baseDir = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrWhiteSpace(baseDir))
        {
            baseDir = Path.GetTempPath();
        }

        return Path.Combine(baseDir, "MarkupToPlain", "google-credentials.json");
    }

    /// <summary>Gets the resolved storage file path.</summary>
    public string CredentialFilePath => _credentialFilePath;

    /// <inheritdoc />
    public async Task<GoogleAuthenticationResult?> LoadAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!File.Exists(_credentialFilePath))
        {
            return null;
        }

        var json = await File.ReadAllTextAsync(_credentialFilePath, Encoding.UTF8, cancellationToken).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        return TryDeserialize(json);
    }

    /// <inheritdoc />
    public async Task SaveAsync(GoogleAuthenticationResult credential, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(credential);
        cancellationToken.ThrowIfCancellationRequested();

        var directory = Path.GetDirectoryName(_credentialFilePath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var json = JsonSerializer.Serialize(credential, JsonOptions);
        await File.WriteAllTextAsync(_credentialFilePath, json, new UTF8Encoding(false), cancellationToken).ConfigureAwait(false);

        if (OperatingSystem.IsLinux() || OperatingSystem.IsMacOS())
        {
            File.SetUnixFileMode(_credentialFilePath, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
    }

    /// <inheritdoc />
    public Task ClearAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (File.Exists(_credentialFilePath))
        {
            File.Delete(_credentialFilePath);
        }

        return Task.CompletedTask;
    }

    private static GoogleAuthenticationResult? TryDeserialize(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<GoogleAuthenticationResult>(json, JsonOptions);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
