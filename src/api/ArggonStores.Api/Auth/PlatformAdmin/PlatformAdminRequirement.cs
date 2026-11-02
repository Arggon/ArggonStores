using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;

namespace ArggonStores.Api.Auth.PlatformAdmin;

/// <summary>
/// F18 — scheme-bound PlatformAdmin authorization. Never satisfied by a role-string check.
/// </summary>
public sealed class PlatformAdminRequirement : IAuthorizationRequirement
{
}

/// <summary>
/// Requires: authenticated via the PlatformAdmin scheme, <c>groups</c> ∋ <c>PlatformAdmin:GroupId</c>,
/// no StoreId (P2-2 / A4), kill switch on (F19).
/// </summary>
public sealed class PlatformAdminAuthorizationHandler : AuthorizationHandler<PlatformAdminRequirement>
{
    private readonly IOptionsMonitor<PlatformAdminOptions> _options;

    public PlatformAdminAuthorizationHandler(IOptionsMonitor<PlatformAdminOptions> options)
    {
        _options = options;
    }

    protected override Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        PlatformAdminRequirement requirement)
    {
        var opts = _options.CurrentValue;
        if (!opts.Enabled)
            return Task.CompletedTask;

        var user = context.User;
        if (user?.Identity?.IsAuthenticated != true)
            return Task.CompletedTask;

        // Scheme-bound: only identities authenticated by the PlatformAdmin handler count (F18).
        var adminIdentity = user.Identities.FirstOrDefault(i =>
            i.IsAuthenticated &&
            string.Equals(i.AuthenticationType, PlatformAdminAuthDefaults.AuthenticationScheme, StringComparison.Ordinal));
        if (adminIdentity is null)
            return Task.CompletedTask;

        // A4 / P2-2 — admin principal must never carry StoreId.
        if (user.FindFirst("StoreId") is not null || adminIdentity.FindFirst("StoreId") is not null)
            return Task.CompletedTask;

        var groupId = opts.GroupId?.Trim();
        if (string.IsNullOrEmpty(groupId))
            return Task.CompletedTask;

        var inGroup = user.FindAll(PlatformAdminAuthDefaults.GroupsClaimType)
            .Concat(adminIdentity.FindAll(PlatformAdminAuthDefaults.GroupsClaimType))
            .Any(c => string.Equals(c.Value, groupId, StringComparison.OrdinalIgnoreCase));

        if (!inGroup)
            return Task.CompletedTask;

        context.Succeed(requirement);
        return Task.CompletedTask;
    }
}
