using ArggonStores.Domain.Webhooks;
using Microsoft.Extensions.Options;

namespace ArggonStores.Api.Options;

/// <summary>#845: fails host startup on out-of-bounds webhook requeue limits.</summary>
public sealed class WebhookRequeueOptionsValidator : IValidateOptions<WebhookRequeueOptions>
{
    public ValidateOptionsResult Validate(string? name, WebhookRequeueOptions options)
    {
        var failures = options.Validate();
        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}
