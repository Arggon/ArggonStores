using ArggonStores.Domain.Webhooks;
using Microsoft.Extensions.Options;

namespace ArggonStores.Api.Options;


public sealed class WebhookRequeueOptionsValidator : IValidateOptions<WebhookRequeueOptions>
{
    public ValidateOptionsResult Validate(string? name, WebhookRequeueOptions options)
    {
        var failures = options.Validate();
        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}
