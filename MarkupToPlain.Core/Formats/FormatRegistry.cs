using System;
using System.Collections.Generic;
using System.Linq;

namespace MarkupToPlain.Core.Formats;

/// <summary>Maintains registered format descriptors, readers, writers, and validators.</summary>
public sealed class FormatRegistry
{
    private readonly Dictionary<FormatIdentifier, FormatDescriptor> _descriptors = new();
    private readonly Dictionary<FormatIdentifier, IFormatReader> _readers = new();
    private readonly Dictionary<FormatIdentifier, IFormatWriter> _writers = new();
    private readonly Dictionary<FormatIdentifier, IFormatValidator> _validators = new();

    /// <summary>Registers a format descriptor.</summary>
    public void RegisterDescriptor(FormatDescriptor descriptor)
    {
        ArgumentNullException.ThrowIfNull(descriptor);
        _descriptors[descriptor.Id] = descriptor;
    }

    /// <summary>Registers a format reader along with its descriptor.</summary>
    public void RegisterReader(IFormatReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        _descriptors[reader.Descriptor.Id] = reader.Descriptor;
        _readers[reader.Descriptor.Id] = reader;
    }

    /// <summary>Registers a format writer along with its descriptor.</summary>
    public void RegisterWriter(IFormatWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        _descriptors[writer.Descriptor.Id] = writer.Descriptor;
        _writers[writer.Descriptor.Id] = writer;
    }

    /// <summary>Registers a format validator.</summary>
    public void RegisterValidator(IFormatValidator validator)
    {
        ArgumentNullException.ThrowIfNull(validator);
        _validators[validator.FormatId] = validator;
    }

    /// <summary>Gets all registered format descriptors ordered by identifier.</summary>
    public IReadOnlyList<FormatDescriptor> GetDescriptors() =>
        _descriptors.Values.OrderBy(static d => d.Id.Value, StringComparer.Ordinal).ToArray();

    /// <summary>Gets a descriptor by identifier.</summary>
    public FormatDescriptor? GetDescriptor(FormatIdentifier formatId) =>
        _descriptors.GetValueOrDefault(formatId);

    /// <summary>Gets a reader by identifier.</summary>
    public IFormatReader? GetReader(FormatIdentifier formatId) =>
        _readers.GetValueOrDefault(formatId);

    /// <summary>Gets a writer by identifier.</summary>
    public IFormatWriter? GetWriter(FormatIdentifier formatId) =>
        _writers.GetValueOrDefault(formatId);

    /// <summary>Gets a validator by identifier.</summary>
    public IFormatValidator? GetValidator(FormatIdentifier formatId) =>
        _validators.GetValueOrDefault(formatId);

    /// <summary>Finds descriptors matching a file extension.</summary>
    public IReadOnlyList<FormatDescriptor> FindByExtension(string? extension)
    {
        if (string.IsNullOrWhiteSpace(extension))
        {
            return Array.Empty<FormatDescriptor>();
        }

        return _descriptors.Values
            .Where(d => d.SupportsExtension(extension))
            .OrderBy(static d => d.Id.Value, StringComparer.Ordinal)
            .ToArray();
    }

    /// <summary>Finds descriptors matching a MIME media type.</summary>
    public IReadOnlyList<FormatDescriptor> FindByMediaType(string? mediaType)
    {
        if (string.IsNullOrWhiteSpace(mediaType))
        {
            return Array.Empty<FormatDescriptor>();
        }

        return _descriptors.Values
            .Where(d => d.SupportsMediaType(mediaType))
            .OrderBy(static d => d.Id.Value, StringComparer.Ordinal)
            .ToArray();
    }
}
