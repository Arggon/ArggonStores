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
    public void Options_Defaults_AreValid()
    {
        var options = new WebhookRequeueOptions();
        Assert.Equal(64 * 1024, WebhookRequeuePolicy.MaxBodyBytes);
        Assert.Equal(20, options.MaxRequeuesPerEvent);
        Assert.Equal(TimeSpan.FromSeconds(30), options.Cooldown);
        Assert.Equal(TimeSpan.FromMinutes(15), options.CappedInterval);
        Assert.Empty(options.Validate());
    }

    [Theory]
    [InlineData(0, 30, 900)]
    [InlineData(1001, 30, 900)]
    [InlineData(20, -1, 900)]
    [InlineData(20, 3601, 3601)]
    [InlineData(20, 30, 59)]
    [InlineData(20, 30, 86401)]
    [InlineData(20, 600, 300)]
    public void Options_OutOfBounds_FailValidation(int max, int cooldownSeconds, int cappedSeconds)
    {
        var options = new WebhookRequeueOptions
        {
            MaxRequeuesPerEvent = max,
            Cooldown = TimeSpan.FromSeconds(cooldownSeconds),
            CappedInterval = TimeSpan.FromSeconds(cappedSeconds),
        };
        Assert.NotEmpty(options.Validate());
    }

    [Fact]
    public void Options_Validator_FailsOnBadOptions()
    {
        var validator = new ArggonStores.Api.Options.WebhookRequeueOptionsValidator();
        Assert.True(validator.Validate(null, new WebhookRequeueOptions()).Succeeded);
        Assert.True(validator.Validate(null, new WebhookRequeueOptions { MaxRequeuesPerEvent = 0 }).Failed);
    }
}
