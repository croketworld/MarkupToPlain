using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading.Tasks;
using MarkupToPlain.CLI.Commands;
using MarkupToPlain.Formats;
using Xunit;

namespace MarkupToPlain.CLI.Tests;

/// <summary>Checks that a damaged file does not stop the others and that what is left out is told.</summary>
public sealed class CliDamagedAndOmittedTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("mtp-damaged-").FullName;

    /// <summary>Verifies the rest of a folder is converted when the list of files of a package is damaged.</summary>
    [Fact]
    public async Task ADamagedPackageDoesNotStopTheFolder()
    {
        var source = Directory.CreateDirectory(Path.Combine(_folder, "in")).FullName;
        var target = Path.Combine(_folder, "out");
        var bytes = Workbook("<row r=\"1\"><c r=\"A1\"><v>1</v></c></row>");
        bytes[LastIndexOf(bytes, [0x50, 0x4B, 0x05, 0x06]) + 10] = 90;
        await File.WriteAllBytesAsync(Path.Combine(source, "a.xlsx"), bytes).ConfigureAwait(true);
        await File.WriteAllTextAsync(Path.Combine(source, "b.md"), "Hola").ConfigureAwait(true);

        var (code, _, error) = await RunAsync("clean", source, "--output", target).ConfigureAwait(true);

        Assert.Equal(CliExitCodes.RuntimeError, code);
        Assert.Contains("a.xlsx", error, StringComparison.Ordinal);
        Assert.Equal("Hola", (await File.ReadAllTextAsync(Path.Combine(target, "b.txt")).ConfigureAwait(true)).Trim());

        Assert.NotEqual(CliExitCodes.Success, (await RunAsync("validate", Path.Combine(source, "a.xlsx")).ConfigureAwait(true)).Code);
        Assert.DoesNotContain("   at ", (await RunAsync("inspect", Path.Combine(source, "a.xlsx")).ConfigureAwait(true)).Error, StringComparison.Ordinal);
    }

    /// <summary>Verifies the person is told about the tables and formulas that are not in the result.</summary>
    [Fact]
    public async Task WhatIsLeftOutIsTold()
    {
        var book = Path.Combine(_folder, "a.xlsx");
        await File.WriteAllBytesAsync(book, Workbook("<row r=\"1\"><c r=\"A1\"><v>1</v></c><c r=\"B1\"><f>A1+1</f></c></row>")).ConfigureAwait(true);
        var (code, output, error) = await RunAsync("convert", book, "--to", "csv", "--output", "-", "--lang", "es-ES").ConfigureAwait(true);
        Assert.Equal((CliExitCodes.Success, "1"), (code, output.Trim()));
        Assert.Contains("fórmulas sin valor guardado, que quedan en blanco: 1", error, StringComparison.Ordinal);

        var tables = Path.Combine(_folder, "b.md");
        await File.WriteAllTextAsync(tables, "| a |\n|---|\n| 1 |\n\ntexto\n\n| b |\n|---|\n| 2 |\n").ConfigureAwait(true);
        string[] conversion = ["convert", tables, "--to", "csv", "--output", "-"];
        Assert.Contains("only the first table", (await RunAsync([.. conversion, "--lang", "en-GB"]).ConfigureAwait(true)).Error, StringComparison.Ordinal);
        Assert.Empty((await RunAsync([.. conversion, "--loss-policy", "allow"]).ConfigureAwait(true)).Error);
    }

    /// <summary>Verifies an extension is accepted as the name of the format.</summary>
    [Theory]
    [InlineData("md")]
    [InlineData(".md")]
    [InlineData("markdown")]
    public async Task TheExtensionIsAFormatName(string format)
    {
        var page = Path.Combine(_folder, "a.html");
        await File.WriteAllTextAsync(page, "<h1>Hola</h1>").ConfigureAwait(true);
        var (code, output, _) = await RunAsync("convert", page, "--to", format, "--output", "-").ConfigureAwait(true);
        Assert.Equal((CliExitCodes.Success, "# Hola"), (code, output.Trim()));
    }

    /// <inheritdoc/>
    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private static byte[] Workbook(string rows)
    {
        using var memory = new MemoryStream();
        using (var archive = new ZipArchive(memory, ZipArchiveMode.Create, leaveOpen: true))
        {
            const string Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
            const string Office = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
            const string Package = "http://schemas.openxmlformats.org/package/2006/relationships";
            Add(archive, "[Content_Types].xml", "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"/>");
            Add(archive, "_rels/.rels", $"<Relationships xmlns=\"{Package}\"><Relationship Id=\"r1\" Type=\"{Office}/officeDocument\" Target=\"xl/workbook.xml\"/></Relationships>");
            Add(archive, "xl/workbook.xml", $"<workbook xmlns=\"{Main}\" xmlns:r=\"{Office}\"><sheets><sheet name=\"A\" sheetId=\"1\" r:id=\"r1\"/></sheets></workbook>");
            Add(archive, "xl/_rels/workbook.xml.rels", $"<Relationships xmlns=\"{Package}\"><Relationship Id=\"r1\" Type=\"{Office}/worksheet\" Target=\"worksheets/sheet1.xml\"/></Relationships>");
            Add(archive, "xl/worksheets/sheet1.xml", $"<worksheet xmlns=\"{Main}\"><sheetData>{rows}</sheetData></worksheet>");
        }

        return memory.ToArray();
    }

    private static void Add(ZipArchive archive, string name, string content)
    {
        using var writer = new StreamWriter(archive.CreateEntry(name).Open());
        writer.Write(content);
    }

    private static int LastIndexOf(byte[] bytes, byte[] mark) => bytes.AsSpan().LastIndexOf(mark);

    private static async Task<(int Code, string Output, string Error)> RunAsync(params string[] args)
    {
        using var input = new StringReader(string.Empty);
        using var output = new StringWriter();
        using var error = new StringWriter();
        var context = new CliContext(FormatCatalog.CreateDefaultEngine(), input, output, error);
        var code = await CommandDispatcher.RunAsync(args, context).ConfigureAwait(true);
        return (code, output.ToString(), error.ToString());
    }
}
