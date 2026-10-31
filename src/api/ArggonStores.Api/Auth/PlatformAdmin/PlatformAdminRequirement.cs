using Microsoft.AspNetCore.Authorization;

namespace ArggonStores.Api.Auth.PlatformAdmin;

/// <summary>
/// F18 — scheme-bound PlatformAdmin authorization. Never satisfied by a role-string check.
/// </summary>
public sealed class PlatformAdminRequirement : IAuthorizationRequirement
{
}

/// <summary>
/// Requires: authenticated via the PlatformAdmin scheme, admin group claim present,
/// no StoreId (P2-2 / A4), kill switch on (F19).
/// </summary>
public sealed class PlatformAdminAuthorizationHandler : AuthorizationHandler<PlatformAdminRequirement>
{
    private readonly PlatformAdminOptions _options;

    public PlatformAdminAuthorizationHandler(Microsoft.Extensions.Options.IOptions<PlatformAdminOptions> options)
    {
        _options = options.Value;
    }

    protected override Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        PlatformAdminRequirement requirement)
    {
        if (!_options.Enabled)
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

        var groupId = _options.AdminGroupId?.Trim();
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
