namespace ArggonStores.Tests.Billing.Invoicing;

/// <summary>#974: platform invoicing ports must not touch merchant fiscal surface.</summary>
public class PlatformInvoicingArchitectureTests
{
    private static readonly string RepoRoot = Path.GetFullPath(
        Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));

    [Fact]
    public void ApplicationBillingInvoicing_DefinesRequiredPorts_AndForbidsMerchantFiscal()
    {
        var invoicingDir = Path.Combine(
            RepoRoot, "src", "api", "ArggonStores.Application", "Billing", "Invoicing");
        Assert.True(Directory.Exists(invoicingDir), $"Missing {invoicingDir}");

        var required = new[]
        {
            "IPlatformSubscriptionInvoiceOutbox.cs",
            "IPlatformSubscriptionInvoicingGateway.cs",
            "IPlatformFiscalIssuerResolver.cs",
            "IPlatformInvoicePdfRenderer.cs",
            "PlatformArcaQrPayloadBuilder.cs",
        };
        foreach (var name in required)
            Assert.True(File.Exists(Path.Combine(invoicingDir, name)), $"Missing {name}");

        var gateway = File.ReadAllText(Path.Combine(invoicingDir, "IPlatformSubscriptionInvoicingGateway.cs"));
        Assert.Contains("RequestCaeAsync", gateway, StringComparison.Ordinal);
        Assert.Contains("ConsultComprobanteAsync", gateway, StringComparison.Ordinal);
        Assert.Contains("GetLastAuthorizedNumberAsync", gateway, StringComparison.Ordinal);

        var forbidden = new[]
        {
            "IFiscalInvoicingGateway",
            "IFiscalCredentialResolver",
            "MerchantFiscalAuthorization",
            "IMercadoPagoGateway",
            "IStoreMercadoPagoResolver",
            "WSAA",
            "WSFE",
            "Soap",
            "HttpClient",
        };

        var violations = new List<string>();
        foreach (var file in Directory.EnumerateFiles(invoicingDir, "*.cs", SearchOption.AllDirectories))
        {
            var text = File.ReadAllText(file);
            foreach (var token in forbidden)
            {
                if (text.Contains(token, StringComparison.Ordinal))
                    violations.Add($"{Path.GetFileName(file)}: {token}");
            }
        }

        Assert.True(violations.Count == 0,
            "Application.Billing.Invoicing references forbidden tokens:\n  - " +
            string.Join("\n  - ", violations));
    }

    [Fact]
    public void Program_WiresInMemoryPdfBlobStore_NotAzureAdapter()
    {
        // #1256 M2: in-memory blob + stub renderer only inside Development/Testing.
        // Other environments leave IPlatformInvoicePdfBlobStore unwired → PdfBlobUri null.
        var program = Path.Combine(RepoRoot, "src", "api", "ArggonStores.Api", "Program.cs");
        Assert.True(File.Exists(program), $"Missing {program}");
        var text = File.ReadAllText(program);
        Assert.Contains("InMemoryPlatformInvoicePdfBlobStore", text, StringComparison.Ordinal);
        Assert.Contains("StubPlatformInvoicePdfRenderer", text, StringComparison.Ordinal);
        Assert.Contains("IsDevelopment()", text, StringComparison.Ordinal);
        Assert.Contains("IsEnvironment(\"Testing\")", text, StringComparison.Ordinal);
        // Registration is gated — the AddSingleton lines must sit inside the Dev/Testing if.
        var gatedIdx = text.IndexOf(
            "if (builder.Environment.IsDevelopment() || builder.Environment.IsEnvironment(\"Testing\"))",
            StringComparison.Ordinal);
        Assert.True(gatedIdx >= 0, "Dev/Testing gate for PDF DI is missing");
        var memIdx = text.IndexOf("InMemoryPlatformInvoicePdfBlobStore", gatedIdx, StringComparison.Ordinal);
        Assert.True(memIdx > gatedIdx, "InMemory blob store must be registered inside the Dev/Testing gate");
        Assert.DoesNotContain("AzurePlatformInvoicePdf", text, StringComparison.Ordinal);
        Assert.DoesNotContain("BlobServiceClient", text, StringComparison.Ordinal);

        var infraDir = Path.Combine(
            RepoRoot, "src", "api", "ArggonStores.Infrastructure", "Billing", "Invoicing");
        var infraFiles = Directory.EnumerateFiles(infraDir, "*.cs").Select(Path.GetFileName).ToHashSet();
        Assert.Contains("InMemoryPlatformInvoicePdfBlobStore.cs", infraFiles);
        Assert.Contains("StubPlatformInvoicePdfRenderer.cs", infraFiles);
        Assert.DoesNotContain("AzurePlatformInvoicePdfBlobStore.cs", infraFiles);
    }

    [Fact]
    public void SandboxFakes_Exist_ForHomologacionMatrix()
    {
        var sandbox = Path.Combine(RepoRoot, "tests", "ArggonStores.Api.Tests", "Billing", "Sandbox");
        Assert.True(File.Exists(Path.Combine(sandbox, "FakePlatformWsfeGateway.cs")));
        Assert.True(File.Exists(Path.Combine(sandbox, "FakePlatformFiscalIssuerResolver.cs")));
        Assert.True(File.Exists(Path.Combine(sandbox, "FakePlatformSubscriptionInvoiceOutbox.cs")));
        Assert.True(File.Exists(Path.Combine(sandbox, "FakePlatformInvoicePdfRenderer.cs")));
        Assert.True(File.Exists(Path.Combine(sandbox, "FakePlatformInvoicePdfBlobStore.cs")));
    }
}
