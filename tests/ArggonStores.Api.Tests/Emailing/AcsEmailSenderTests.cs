using ArggonStores.Application.Email;
using ArggonStores.Infrastructure.Emailing;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;

namespace ArggonStores.Tests.Emailing;

public class AcsEmailSenderTests
{
    private static AcsEmailSender Create(IAcsEmailTransport transport, EmailOptions? options = null)
    {
        options ??= new EmailOptions
        {
            Provider = EmailProvider.Acs,
            FromAddress = "noreply@arggon.example",
            Acs = new AcsEmailOptions { Endpoint = "https://example.communication.azure.com" },
        };
        return new AcsEmailSender(
            Options.Create(options),
            transport,
            NullLogger<AcsEmailSender>.Instance);
    }

    private static EmailMessage Msg(string? idempotency = "constancia-acuse:T1:Baja") =>
        new()
        {
            To = "merchant@tienda.example",
            Subject = "Constancia",
            HtmlBody = "<p>hi</p>",
            TextBody = "hi",
            MessageType = "constancia-acuse",
            IdempotencyKey = idempotency,
            StoreId = Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee"),
        };

    [Fact]
    public async Task SendAsync_Succeeded_ReturnsOkWithOperationId()
    {
        var transport = new Mock<IAcsEmailTransport>(MockBehavior.Strict);
        transport
            .Setup(t => t.SendOnceAsync(It.IsAny<AcsTransportRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AcsTransportResult.Succeeded("op-123"));

        var result = await Create(transport.Object).SendAsync(Msg());

        Assert.True(result.Succeeded);
        Assert.False(result.Ambiguous);
        Assert.Equal("op-123", result.ProviderMessageId);
        transport.Verify(
            t => t.SendOnceAsync(
                It.Is<AcsTransportRequest>(r =>
                    r.IdempotencyKey == "constancia-acuse:T1:Baja"
                    && r.RecipientAddress == "merchant@tienda.example"
                    && r.SenderAddress == "noreply@arggon.example"),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task SendAsync_RetryableThenSuccess_RetriesWithBackoff()
    {
        var transport = new Mock<IAcsEmailTransport>(MockBehavior.Strict);
        var calls = 0;
        transport
            .Setup(t => t.SendOnceAsync(It.IsAny<AcsTransportRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() =>
            {
                calls++;
                return calls < 3
                    ? new AcsTransportResult.Failed("http-429", Retryable: true)
                    : new AcsTransportResult.Succeeded("op-ok");
            });

        var result = await Create(transport.Object).SendAsync(Msg());

        Assert.True(result.Succeeded);
        Assert.Equal(3, calls);
    }

    [Fact]
    public async Task SendAsync_NonRetryableFailure_DoesNotRetry()
    {
        var transport = new Mock<IAcsEmailTransport>(MockBehavior.Strict);
        transport
            .Setup(t => t.SendOnceAsync(It.IsAny<AcsTransportRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AcsTransportResult.Failed("http-400", Retryable: false));

        var result = await Create(transport.Object).SendAsync(Msg());

        Assert.False(result.Succeeded);
        Assert.False(result.Ambiguous);
        transport.Verify(
            t => t.SendOnceAsync(It.IsAny<AcsTransportRequest>(), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task SendAsync_Ambiguous_ReturnsUnknown_WithoutRetry()
    {
        var transport = new Mock<IAcsEmailTransport>(MockBehavior.Strict);
        transport
            .Setup(t => t.SendOnceAsync(It.IsAny<AcsTransportRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AcsTransportResult.Ambiguous("op-amb", "not-completed"));

        var result = await Create(transport.Object).SendAsync(Msg());

        Assert.False(result.Succeeded);
        Assert.True(result.Ambiguous);
        Assert.Equal("op-amb", result.ProviderMessageId);
        transport.Verify(
            t => t.SendOnceAsync(It.IsAny<AcsTransportRequest>(), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public void ToStableGuid_IsDeterministic()
    {
        var a = AzureAcsEmailTransport.ToStableGuid("constancia-acuse:T1:Baja");
        var b = AzureAcsEmailTransport.ToStableGuid("constancia-acuse:T1:Baja");
        var c = AzureAcsEmailTransport.ToStableGuid("constancia-acuse:T2:Baja");
        Assert.Equal(a, b);
        Assert.NotEqual(a, c);
    }
}
