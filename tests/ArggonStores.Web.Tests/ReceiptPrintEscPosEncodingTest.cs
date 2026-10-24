using System.Diagnostics;
using System.Text.Json;

namespace ArggonStores.Web.Tests;

/// <summary>
/// Byte-stream tests for <c>wwwroot/js/receipt-print.js</c> (#852): the receipt
/// selects the PC858 code page (<c>ESC t 19</c>) right after <c>ESC @</c> and
/// encodes text with that page, so accented Spanish text prints correctly
/// instead of as UTF-8 mojibake. The module is executed with Node (also used
/// by the pipeline for the Tailwind build), not reimplemented in C#.
/// </summary>
public class ReceiptPrintEscPosEncodingTest
{
    private static string ModulePath()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "ArggonStores.slnx")))
        {
            dir = dir.Parent;
        }

        Assert.NotNull(dir);
        var path = Path.Combine(dir!.FullName, "src", "blazor", "ArggonStores.Web", "wwwroot", "js", "receipt-print.js");
        Assert.True(File.Exists(path), $"receipt-print.js not found at {path}");
        return path;
    }

    /// <summary>Runs <paramref name="expression"/> against the module and returns its bytes.</summary>
    private static byte[] RunModule(string expression)
    {
        // Import the source as a data: URL so Node treats it as ESM without a
        // package.json "type" lookup (avoids MODULE_TYPELESS_PACKAGE_JSON).
        var source = Convert.ToBase64String(File.ReadAllBytes(ModulePath()));
        var url = "data:text/javascript;base64," + source;
        var script = $"const m = await import({JsonSerializer.Serialize(url)});\n" +
                     $"process.stdout.write(JSON.stringify(Array.from({expression})));\n";
        var scriptPath = Path.Combine(Path.GetTempPath(), $"receipt-print-test-{Guid.NewGuid():N}.mjs");
        File.WriteAllText(scriptPath, script);
        try
        {
            var psi = new ProcessStartInfo("node", [scriptPath])
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
            };
            using var process = Process.Start(psi)!;
            var stdoutTask = process.StandardOutput.ReadToEndAsync();
            var stderrTask = process.StandardError.ReadToEndAsync();
            Assert.True(process.WaitForExit(30_000), "node timed out");
            var stdout = stdoutTask.Result;
            var stderr = stderrTask.Result;
            Assert.True(process.ExitCode == 0, $"node failed: {stderr}");
            Assert.DoesNotContain("MODULE_TYPELESS_PACKAGE_JSON", stderr);
            return JsonSerializer.Deserialize<int[]>(stdout)!.Select(b => (byte)b).ToArray();
        }
        finally
        {
            File.Delete(scriptPath);
        }
    }

    [Fact]
    public void ReceiptStream_SelectsPc858CodePage_RightAfterInit()
    {
        var bytes = RunModule("m.buildReceiptCommands({ storeName: 'Almacén Ñandú', receiptNumber: 'R-1' })");

        Assert.Equal(new byte[] { 0x1B, 0x40, 0x1B, 0x74, 19 }, bytes[..5]);
    }

    [Fact]
    public void SpanishText_EncodesToPc858Bytes()
    {
        var bytes = RunModule("m.encodeCp858('Ñandú café ¿Sí? ¡NO VÁLIDO! 20° Ü')");

        byte[] expected =
        [
            0xA5, (byte)'a', (byte)'n', (byte)'d', 0xA3, (byte)' ',
            (byte)'c', (byte)'a', (byte)'f', 0x82, (byte)' ',
            0xA8, (byte)'S', 0xA1, (byte)'?', (byte)' ',
            0xAD, (byte)'N', (byte)'O', (byte)' ', (byte)'V', 0xB5, (byte)'L', (byte)'I', (byte)'D', (byte)'O', (byte)'!', (byte)' ',
            (byte)'2', (byte)'0', 0xF8, (byte)' ', 0x9A,
        ];
        Assert.Equal(expected, bytes);
    }

    [Fact]
    public void UnsupportedCharacters_FallBackToAscii_NeverRawUtf8()
    {
        // ő (no PC858 slot) strips its accent; “ ” become plain quotes; ✓ has no
        // ASCII form so it becomes '?'. No byte may come from a UTF-8 sequence.
        var bytes = RunModule("m.encodeCp858('Gődőr “x” ✓')");

        Assert.Equal("Godor \"x\" ?"u8.ToArray(), bytes);
    }

    [Fact]
    public void AsciiText_IsUnchanged()
    {
        var bytes = RunModule("m.encodeCp858('TOTAL: $1.234,50')");

        Assert.Equal("TOTAL: $1.234,50"u8.ToArray(), bytes);
    }

    [Fact]
    public void Emoji_SurrogatePair_BecomesExactlyOneQuestionMark()
    {
        var bytes = RunModule("m.encodeCp858('a\\u{1F600}b')");

        Assert.Equal("a?b"u8.ToArray(), bytes);
    }

    [Fact]
    public void EuroSign_MapsToPc858_0xD5()
    {
        var bytes = RunModule("m.encodeCp858('€5')");

        Assert.Equal(new byte[] { 0xD5, (byte)'5' }, bytes);
    }

    [Fact]
    public void NoBreakSpace_MapsToPc858_0xFF()
    {
        var bytes = RunModule("m.encodeCp858('a\\u00A0b')");

        Assert.Equal(new byte[] { (byte)'a', 0xFF, (byte)'b' }, bytes);
    }
}
