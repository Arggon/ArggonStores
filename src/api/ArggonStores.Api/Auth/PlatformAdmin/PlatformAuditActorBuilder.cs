using System.Globalization;
using System.Security.Claims;
using ArggonStores.Application.PlatformAdmin;
using ArggonStores.Domain.Exceptions;

namespace ArggonStores.Api.Auth.PlatformAdmin;

/// <summary>
/// F12 / F16 — captures the audited actor fields from the validated PlatformAdmin principal
/// (Entra <c>oid</c>/<c>tid</c>, step-up <c>auth_time</c>/<c>amr</c>/<c>acrs</c>). Shared by every
/// PlatformAdmin write surface so the insert-only <c>PlatformAudits</c> row is built identically.
/// Never returns email/name (no PII).
/// </summary>
public static class PlatformAuditActorBuilder
{
    public static PlatformAuditActor Build(ClaimsPrincipal user, HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(context);

        var oid = user.FindFirstValue(PlatformAdminAuthDefaults.ObjectIdClaimType)
            ?? user.FindFirstValue(PlatformAdminAuthDefaults.ObjectIdClaimTypeMapped);
        if (string.IsNullOrWhiteSpace(oid))
            throw new DomainValidationException("Admin principal is missing oid.");

        var tid = user.FindFirstValue(PlatformAdminAuthDefaults.TenantIdClaimType)
            ?? user.FindFirstValue(PlatformAdminAuthDefaults.TenantIdClaimTypeMapped);
        if (string.IsNullOrWhiteSpace(tid))
            throw new DomainValidationException("Admin principal is missing tid.");

        long? authTime = null;
        var authTimeRaw = user.FindFirstValue(PlatformAdminAuthDefaults.AuthTimeClaimType);
        if (long.TryParse(authTimeRaw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var at))
            authTime = at;

        var amr = string.Join(
            ',',
            user.FindAll(PlatformAdminAuthDefaults.AmrClaimType)
                .Concat(user.FindAll(PlatformAdminAuthDefaults.AmrClaimTypeMapped))
                .Select(c => c.Value)
                .Where(v => !string.IsNullOrWhiteSpace(v))
                .Distinct(StringComparer.Ordinal));

        var acrs = string.Join(
            ',',
            user.FindAll(PlatformAdminAuthDefaults.AcrsClaimType)
                .Select(c => c.Value)
                .Where(v => !string.IsNullOrWhiteSpace(v))
                .Distinct(StringComparer.Ordinal));

        var correlationId = Guid.TryParse(context.TraceIdentifier, out var parsed)
            ? parsed
            : Guid.NewGuid();

        return new PlatformAuditActor
        {
            ActorOid = oid,
            ActorTid = tid,
            AuthTime = authTime,
            AmrSummary = string.IsNullOrEmpty(amr) ? null : amr,
            AcrsSummary = string.IsNullOrEmpty(acrs) ? null : acrs,
            CorrelationId = correlationId,
        };
    }
}
