using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;

namespace ArggonStores.Tests.Billing.Refund;

public sealed class SubscriptionChargeRefundAttemptTests
{
    [Fact]
    public void BuildIdempotencyKey_IsStablePerCharge()
    {
        var id = Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee");
        Assert.Equal("arrep-refund:aaaaaaaabbbbccccddddeeeeeeeeeeee", SubscriptionChargeRefundAttempt.BuildIdempotencyKey(id));
    }

    [Fact]
    public void MarkSucceeded_IsIdempotent_AndRejectsFromPending()
    {
        var now = DateTime.Parse("2026-11-05T16:00:00Z").ToUniversalTime();
        var attempt = SubscriptionChargeRefundAttempt.CreatePending(
            Guid.NewGuid(), Guid.NewGuid(), "pay-1", 19999m, now);
        Assert.Throws<DomainValidationException>(() => attempt.MarkSucceeded("r1", now));

        attempt.MarkRequested(now);
        attempt.MarkSucceeded("r1", now);
        Assert.Equal(SubscriptionChargeRefundAttemptStatus.Succeeded, attempt.Status);
        attempt.MarkSucceeded("r1", now.AddMinutes(1)); // idempotent
        Assert.Equal("r1", attempt.MpRefundId);
    }
}
