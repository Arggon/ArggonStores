using ArggonStores.Api.Maintenance;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Tests.Security;

public class ProtectedPayloadHeaderTests
{
    [Theory]
    [InlineData(0xC9, 0xF0)]
    [InlineData(0x9D, 0xF1)]
    public void TryReadKeyId_ReadsTheSixteenBytesThatFollowTheMagic(byte third, byte fourth)
    {
        var keyId = Guid.NewGuid();
        var payload = WebEncoders.Base64UrlEncode([0x09, 0xF0, third, fourth, .. keyId.ToByteArray(), 1, 2, 3]);

        Assert.True(ProtectedPayloadHeader.TryReadKeyId(payload, out var read));

        Assert.Equal(keyId, read);
    }

    [Fact]
    public void TryReadKeyId_ReadsTheFirstSegmentOnly()
    {
        var keyId = Guid.NewGuid();
        var payload = WebEncoders.Base64UrlEncode([0x09, 0xF0, 0xC9, 0xF0, .. keyId.ToByteArray()]) + "." + WebEncoders.Base64UrlEncode([0x09, 0xF0, 0xC9, 0xF0, .. Guid.NewGuid().ToByteArray()]);

        Assert.True(ProtectedPayloadHeader.TryReadKeyId(payload, out var read));

        Assert.Equal(keyId, read);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not-a-payload")]
    [InlineData("CfDY")]
    [InlineData("CfDJ8.random-text-without-padding")]
    public void TryReadKeyId_RejectsWhatIsNotAProtectedValue(string? payload)
    {
        Assert.False(ProtectedPayloadHeader.TryReadKeyId(payload, out var read));

        Assert.Equal(Guid.Empty, read);
    }

    [Theory]
    [InlineData(0x09, 0xF0, 0x00, 0x00)]
    [InlineData(0xC9, 0xF0, 0x09, 0xF0)]
    [InlineData(0x08, 0xF0, 0xC9, 0xF0)]
    public void TryReadKeyId_RejectsAnotherHeader(byte first, byte second, byte third, byte fourth)
    {
        var payload = WebEncoders.Base64UrlEncode([first, second, third, fourth, .. Guid.NewGuid().ToByteArray()]);

        Assert.False(ProtectedPayloadHeader.TryReadKeyId(payload, out _));
    }

    [Fact]
    public void TryReadKeyId_OfAValueOfARealRing_NamesTheKeyWhoseFileProtectedIt()
    {
        var directory = Path.Combine(Path.GetTempPath(), "arggonstores-payload-header-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            using var services = new ServiceCollection()
                .AddDataProtection()
                .PersistKeysToFileSystem(new DirectoryInfo(directory))
                .Services.BuildServiceProvider();
            var payload = services.GetRequiredService<IDataProtectionProvider>().CreateProtector("header-test").Protect("credential");
            var file = Assert.Single(Directory.GetFiles(directory, "key-*.xml"));
            var keyId = Guid.Parse(Path.GetFileName(file)[4..^4]);

            Assert.True(ProtectedPayloadHeader.TryReadKeyId(payload, out var read));

            Assert.Equal(keyId, read);
            Assert.Equal(Path.GetFileName(file)[4..^4], read.ToString("D"));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}

public class DataProtectionKeyRotationCommandLineTests
{
    [Theory]
    [InlineData("inspect", "inspect", false, false)]
    [InlineData("create", "create", false, false)]
    [InlineData("reprotect", "reprotect", false, false)]
    [InlineData("reprotect --no-retire", "reprotect", false, true)]
    [InlineData("verify", "verify", false, false)]
    [InlineData("verify --skip-mercado-pago", "verify", true, false)]
    public void Parse_ReadsThePhaseAndItsOptions(string arguments, string phase, bool skipMercadoPago, bool noRetire)
    {
        var parsed = DataProtectionKeyRotationCommandLine.Parse(
            [DataProtectionKeyRotationCommandLine.Flag, .. arguments.Split(' ')]);

        Assert.True(parsed.IsMaintenance);
        Assert.Null(parsed.UsageError);
        Assert.Equal(phase, parsed.Command?.Name);
        Assert.Equal(skipMercadoPago, parsed.Command?.SkipMercadoPago);
        Assert.Equal(noRetire, parsed.Command?.NoRetire);
    }

    [Fact]
    public void Parse_WithoutTheFlag_IsTheWebApplication()
    {
        var parsed = DataProtectionKeyRotationCommandLine.Parse(["--urls", "http://+:8080"]);

        Assert.False(parsed.IsMaintenance);
        Assert.Null(parsed.UsageError);
        Assert.Null(parsed.Command);
    }

    [Theory]
    [InlineData("")]
    [InlineData("rotate")]
    [InlineData("verify --skip-mercado-pago --skip-mercado-pago")]
    [InlineData("reprotect --no-retire --no-retire")]
    [InlineData("inspect --skip-mercado-pago")]
    [InlineData("reprotect --skip-mercado-pago")]
    [InlineData("verify --no-retire")]
    [InlineData("reprotect --keep-clear-key")]
    [InlineData("verify extra")]
    public void Parse_OfAWrongCommand_IsAUsageError(string arguments)
    {
        var parsed = DataProtectionKeyRotationCommandLine.Parse(
            arguments.Length == 0 ? [DataProtectionKeyRotationCommandLine.Flag] : [DataProtectionKeyRotationCommandLine.Flag, .. arguments.Split(' ')]);

        Assert.True(parsed.IsMaintenance);
        Assert.NotNull(parsed.UsageError);
        Assert.Null(parsed.Command);
    }

    [Fact]
    public void Parse_WithTheFlagAfterAnotherArgument_IsAUsageError()
    {
        var parsed = DataProtectionKeyRotationCommandLine.Parse(["--urls", "http://+:8080", DataProtectionKeyRotationCommandLine.Flag, "inspect"]);

        Assert.True(parsed.IsMaintenance);
        Assert.Contains("first argument", parsed.UsageError);
        Assert.Null(parsed.Command);
    }
}
