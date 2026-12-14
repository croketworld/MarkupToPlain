namespace MarkupToPlain.Core;

/// <summary>Defines a service that converts supported markup content to plain text.</summary>
public interface ITextCleaner
{
    /// <summary>Cleans content according to its file extension.</summary>
    /// <param name="content">Source content to clean.</param>
    /// <param name="extension">File extension identifying the content format.</param>
    /// <returns>The cleaned text.</returns>
    string Clean(string content, string extension);
}

