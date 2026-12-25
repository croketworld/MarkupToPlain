# API Guide

## Quick Start

```csharp
using System.IO;
using System.Threading.Tasks;
using MarkupToPlain.Core.Conversion;
using MarkupToPlain.Formats;

var engine = FormatCatalog.CreateDefaultEngine();
await using var stream = File.OpenRead("input.html");

var result = await engine.ConvertAsync(
    stream,
    sourceFormat: "html",
    targetFormat: "markdown",
    new ConversionOptions { LossPolicy = LossPolicy.Warn });

if (result.Succeeded)
{
    Console.WriteLine(result.Content);
}
```

## Applying Typed IR Transformations

```csharp
using MarkupToPlain.Core.Transformations;

var pipeline = new TransformationPipeline(
[
    new DropBlockKindTransformation("UnknownNode"),
    new NormalizeWhitespaceTransformation(),
    new ReplaceTextTransformation("legacy", "current")
]);
```

## Validating Untrusted Input

```csharp
using var input = FormatInput.FromText(rawXml, fileName: "feed.xml");
var diagnostics = await engine.ValidateAsync(input, new ConversionOptions { MaxInputBytes = 1024 * 1024 });
```
