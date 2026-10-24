using ArggonStores.Domain.Webhooks;

namespace ArggonStores.Tests.Domain;

public class WebhookRequeuePolicyTests
{
    [Fact]
    public void DeliveryKey_IgnoresWhitespaceAndKeyOrder()
    {
        var original = "{\"id\":1001,\"topic\":\"payment\",\"action\":\"payment.updated\",\"data\":{\"id\":\"9\"}}";
        var tweaked = "{ \"data\": { \"id\": \"9\" },\n \"action\": \"Payment.Updated \", \"id\": 1001, \"topic\": \"payment\", \"extra\": true }";

        Assert.Equal(WebhookRequeuePolicy.DeliveryKey(original), WebhookRequeuePolicy.DeliveryKey(tweaked));
    }

    [Theory]
    [InlineData("{\"id\":1002,\"action\":\"payment.updated\"}")]
    [InlineData("{\"id\":1001,\"action\":\"payment.created\"}")]
    public void DeliveryKey_DiffersForNewNotificationIdOrAction(string other)
    {
        Assert.NotEqual(
            WebhookRequeuePolicy.DeliveryKey("{\"id\":1001,\"action\":\"payment.updated\"}"),
            WebhookRequeuePolicy.DeliveryKey(other));
    }

    [Fact]
    public void DeliveryKey_StringAndNumberIdsAreDistinctFromMissingId()
    {
        Assert.Equal("1001|payment.updated", WebhookRequeuePolicy.DeliveryKey("{\"id\":1001,\"action\":\"payment.updated\"}"));
        Assert.Equal("abc|payment.updated", WebhookRequeuePolicy.DeliveryKey("{\"id\":\" abc \",\"action\":\"payment.updated\"}"));
        Assert.Equal("|", WebhookRequeuePolicy.DeliveryKey("{}"));
    }

    [Fact]
    public void DeliveryKey_NonObjectOrMalformed_FallsBackToRawPayload()
    {
        Assert.Equal("[1]", WebhookRequeuePolicy.DeliveryKey("[1]"));
        Assert.Equal("{not json", WebhookRequeuePolicy.DeliveryKey("{not json"));
    }

    [Fact]
    public void Limits_AreBounded()
    {
        Assert.Equal(64 * 1024, WebhookRequeuePolicy.MaxBodyBytes);
        Assert.InRange(WebhookRequeuePolicy.MaxRequeuesPerEvent, 5, 50);
        Assert.True(WebhookRequeuePolicy.Cooldown >= TimeSpan.FromSeconds(30));
    }
}
