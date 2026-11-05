using ArggonStores.Infrastructure.Emailing;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace ArggonStores.Tests.Emailing;

public class AzureAcsEmailTransportTests
{
    [Fact]
    public async Task SendOnceAsync_EmptyIdempotencyKey_FailsClosed_NoClientCall()
    {
        var sut = new AzureAcsEmailTransport(
            Options.Create(new EmailOptions
            {
                Provider = EmailProvider.Acs,
                FromAddress = "noreply@example.com",
                Acs = { Endpoint = "https://example.communication.azure.com" },
            }),
            NullLogger<AzureAcsEmailTransport>.Instance);

        var result = await sut.SendOnceAsync(
            new AcsTransportRequest
            {
                SenderAddress = "noreply@example.com",
                RecipientAddress = "to@example.com",
                Subject = "x",
                HtmlBody = "<p>x</p>",
                IdempotencyKey = null,
            },
            CancellationToken.None);

        var failed = Assert.IsType<AcsTransportResult.Failed>(result);
        Assert.Equal("missing-idempotency-key", failed.ErrorCode);
        Assert.False(failed.Retryable);
    }

    [Fact]
    public void ToStableGuid_IsDeterministic()
    {
        var a = AzureAcsEmailTransport.ToStableGuid("acuse:T1:Baja");
        var b = AzureAcsEmailTransport.ToStableGuid("acuse:T1:Baja");
        Assert.Equal(a, b);
        Assert.False(a == Guid.Empty);
    }
}
