using System.Security.Claims;
using ArggonStores.Api.Extensions;
using ArggonStores.Application.Billing;
using ArggonStores.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace ArggonStores.Api.Filters;

/// <summary>
/// Global staff-store access gate (#973 Slice 2). No-op when Billing:SubscriptionsEnabled is false.
/// Fail-closed for staff tokens when the flag is on.
/// </summary>
public sealed class StoreAccessGateFilter : IAsyncActionFilter
{
    private static readonly HashSet<string> StaffRoles = new(StringComparer.OrdinalIgnoreCase)
    {
        "Manager", "Cashier"
    };

    private readonly IStoreAccessEvaluator _evaluator;
    private readonly BillingOptions _options;
    private readonly TimeProvider _time;

    public StoreAccessGateFilter(
        IStoreAccessEvaluator evaluator,
        IOptions<BillingOptions> options,
        TimeProvider time)
    {
        _evaluator = evaluator;
        _options = options.Value;
        _time = time;
    }

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        // Short-circuit BEFORE resolving DB-backed services so anonymous /
        // flag-off hosts without PosDbContext (e.g. FeaturesConfigTests) never 500.
        if (context.HttpContext.GetEndpoint()?.Metadata.GetMetadata<IAllowAnonymous>() is not null)
        {
            await next();
            return;
        }

        if (!_options.SubscriptionsEnabled)
        {
            await next();
            return;
        }

        var user = context.HttpContext.User;
        var isStaff = user.Identities.Any(i => i.IsAuthenticated)
            && user.Claims.Any(c =>
                (c.Type == ClaimTypes.Role || c.Type == "role")
                && StaffRoles.Contains(c.Value));

        var storeId = user.GetStoreId();
        if (isStaff && storeId is null)
        {
            context.Result = AccessDeniedResult(
                storeId: null,
                status: null,
                accessMode: null,
                required: Array.Empty<string>(),
                denied: "StoreId");
            return;
        }

        if (storeId is null || !isStaff)
        {
            // Customer / platform admin / no store — outside the billing gate.
            await next();
            return;
        }

        // Lazy: only staff+store paths need the subscription cache / PosDbContext.
        var accessCache = context.HttpContext.RequestServices
            .GetRequiredService<IStoreSubscriptionAccessCache>();
        var view = await accessCache.GetAsync(storeId.Value, context.HttpContext.RequestAborted);
        // Missing subscription when flag ON → deny-mutating (BillingSupportExportOnly).
        view ??= StoreSubscriptionView.FromRaw(
            SubscriptionStatus.Cancelled,
            null,
            null,
            DateTime.UnixEpoch);

        var caps = _evaluator.Evaluate(view, _time.GetUtcNow().UtcDateTime);
        var required = ResolveAllowKinds(context);
        if (required.Count == 0)
        {
            context.Result = AccessDeniedResult(
                storeId,
                view.Status.ToString(),
                view.AccessModeRaw?.ToString(),
                Array.Empty<string>(),
                "untagged");
            return;
        }

        StoreAccessAllowKind? deniedKind = null;
        foreach (var kind in required)
        {
            if (KindGranted(kind, caps))
            {
                await next();
                return;
            }

            deniedKind ??= kind;
        }

        context.Result = AccessDeniedResult(
            storeId,
            view.Status.ToString(),
            view.AccessModeRaw?.ToString(),
            required.Select(k => k.ToString()).ToArray(),
            deniedKind?.ToString() ?? "unknown");
    }

    internal static IReadOnlyList<StoreAccessAllowKind> ResolveAllowKinds(ActionExecutingContext context)
    {
        var cad = context.ActionDescriptor as ControllerActionDescriptor;
        if (cad is not null)
        {
            var actionAttrs = cad.MethodInfo
                .GetCustomAttributes(typeof(StoreAccessAllowAttribute), inherit: true)
                .Cast<StoreAccessAllowAttribute>()
                .Select(a => a.Kind)
                .Distinct()
                .ToList();
            if (actionAttrs.Count > 0)
                return actionAttrs;

            var classAttrs = cad.ControllerTypeInfo
                .GetCustomAttributes(typeof(StoreAccessAllowAttribute), inherit: true)
                .Cast<StoreAccessAllowAttribute>()
                .Select(a => a.Kind)
                .Distinct()
                .ToList();
            if (classAttrs.Count > 0)
                return classAttrs;
        }

        return DefaultKindsFor(context);
    }

    private static IReadOnlyList<StoreAccessAllowKind> DefaultKindsFor(ActionExecutingContext context)
    {
        var cad = context.ActionDescriptor as ControllerActionDescriptor;
        var controller = cad?.ControllerName ?? string.Empty;
        var method = context.HttpContext.Request.Method;
        var isRead = HttpMethods.IsGet(method) || HttpMethods.IsHead(method) || HttpMethods.IsOptions(method);

        if (isRead)
        {
            return controller switch
            {
                "Products" or "Categories" or "Customers" or "Storefront"
                    => [StoreAccessAllowKind.CatalogRead],
                // OpsRead → CanBrowseStorefront (design §4.1)
                "Dashboard" or "Sales" or "Cash"
                    => [StoreAccessAllowKind.CatalogRead],
                "Reports" => [StoreAccessAllowKind.Export],
                "Stores" => [StoreAccessAllowKind.StoreMetaRead],
                "Billing" => [StoreAccessAllowKind.Billing],
                "WebhookEventsAdmin" => [StoreAccessAllowKind.Support],
                _ => Array.Empty<StoreAccessAllowKind>(),
            };
        }

        return controller switch
        {
            "Products" or "Categories" or "Customers" or "Stores" or "Storefront"
                => [StoreAccessAllowKind.CatalogMutate],
            "WebhookEventsAdmin" => [StoreAccessAllowKind.Support],
            "Sales" or "Cash" => [StoreAccessAllowKind.PosSale],
            "Billing" => [StoreAccessAllowKind.Billing],
            "Reports" => [StoreAccessAllowKind.Export],
            _ => Array.Empty<StoreAccessAllowKind>(),
        };
    }

    private static bool KindGranted(StoreAccessAllowKind kind, StoreAccessCapabilities caps) => kind switch
    {
        StoreAccessAllowKind.CatalogRead => caps.CanBrowseStorefront,
        StoreAccessAllowKind.CatalogMutate => caps.CanMutateCatalog,
        StoreAccessAllowKind.PosSale => caps.CanCreatePosSale,
        StoreAccessAllowKind.CashierLogin => caps.CanStaffCashierLogin,
        StoreAccessAllowKind.Billing => caps.CanUseBilling,
        StoreAccessAllowKind.Support => caps.CanUseSupport,
        StoreAccessAllowKind.Export => caps.CanExport,
        StoreAccessAllowKind.StoreMetaRead => caps.CanBrowseStorefront || caps.CanUseBilling,
        _ => false,
    };

    private static ObjectResult AccessDeniedResult(
        Guid? storeId,
        string? status,
        string? accessMode,
        IReadOnlyList<string> required,
        string denied)
    {
        var problem = new ProblemDetails
        {
            Type = "about:blank",
            Title = "store_access_denied",
            Status = StatusCodes.Status403Forbidden,
        };
        problem.Extensions["code"] = "store_access_denied";
        if (storeId is { } id)
            problem.Extensions["storeId"] = id;
        if (status is not null)
            problem.Extensions["subscriptionStatus"] = status;
        if (accessMode is not null)
            problem.Extensions["accessMode"] = accessMode;
        problem.Extensions["required"] = required;
        problem.Extensions["deniedCapability"] = denied;
        return new ObjectResult(problem) { StatusCode = StatusCodes.Status403Forbidden };
    }
}
