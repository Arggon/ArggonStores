using System.Diagnostics.Metrics;
using ArggonStores.Application.Billing.Invoicing;
using ArggonStores.Shared.Billing;
using ArggonStores.Shared.Store;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ArggonStores.Application.Billing.Receptor;

public interface IReceptorProfileService
{
    /// <summary>Options for the Condición frente al IVA radios; null when no source is available (→ 503).</summary>
    Task<ReceptorConditionOptionsDto?> GetOptionsAsync(CancellationToken cancellationToken = default);

    Task<ReceptorProfileDto> GetProfileAsync(Guid storeId, CancellationToken cancellationToken = default);

    Task<ReceptorSaveResult> SaveAsync(
        Guid storeId,
        UpdateReceptorProfileRequest request,
        CancellationToken cancellationToken = default);
}

public abstract record ReceptorSaveResult
{
    public sealed record Ok(ReceptorProfileDto Profile) : ReceptorSaveResult;
    public sealed record Invalid(IReadOnlyDictionary<string, string[]> Errors) : ReceptorSaveResult;
    public sealed record Conflict : ReceptorSaveResult;
    public sealed record OptionsUnavailable : ReceptorSaveResult;
    public sealed record StoreNotFound : ReceptorSaveResult;
}

/// <summary>
/// #974 receptor profile (task-974-receptor-doc-required, Designer SPEC rev 3 §8). The API is
/// authoritative: Web mirrors these rules only to flag typos early.
/// </summary>
public sealed class ReceptorProfileService : IReceptorProfileService
{
    /// <summary>
    /// Alias of <see cref="PlatformCbteFchWindow.ErrorOutsideCbteFchWindow"/> so existing tests
    /// and logs keep a single name. #1260 should switch to the window type's constant.
    /// </summary>
    public const string ManualReviewErrorCode = PlatformCbteFchWindow.ErrorOutsideCbteFchWindow;

    internal const string ConditionMissingMessage = "Elegí tu condición frente al IVA.";
    internal const string ConditionNotOfferedMessage =
        "La condición que tenías guardada ya no está disponible. Elegí otra para que podamos emitir tu factura.";
    internal const string CuitEmptyMessage = "Ingresá tu CUIT.";
    internal const string CuitInvalidMessage = "El CUIT debe tener 11 dígitos y un dígito verificador válido.";
    internal const string DniEmptyMessage = "Ingresá tu DNI.";
    internal const string DocEmptyMessage = "Ingresá tu número de documento.";
    internal const string DocInvalidMessage = "El número de documento no es válido.";
    internal const string NameEmptyMessage = "Ingresá tu nombre o razón social.";
    internal const string NameTooLongMessage = "El nombre o razón social puede tener hasta 200 caracteres.";

    private readonly IReceptorProfileRepository _repository;
    private readonly IReceptorConditionCatalog _catalog;
    private readonly IOptionsMonitor<BillingReceptorOptions> _options;
    private readonly TimeProvider _time;
    private readonly ILogger<ReceptorProfileService> _logger;

    public const string MeterName = "ArggonStores.Billing.Receptor";
    private static readonly Meter Meter = new(MeterName, "1.0.0");
    private static readonly Counter<long> RequeueFailedCounter =
        Meter.CreateCounter<long>("billing.receptor.requeue_failed");

    public ReceptorProfileService(
        IReceptorProfileRepository repository,
        IReceptorConditionCatalog catalog,
        IOptionsMonitor<BillingReceptorOptions> options,
        TimeProvider time,
        ILogger<ReceptorProfileService> logger)
    {
        _repository = repository;
        _catalog = catalog;
        _options = options;
        _time = time;
        _logger = logger;
    }

    public static string DniInvalidMessage(int min, int max) =>
        min == max
            ? $"El DNI debe tener {min} números."
            : $"El DNI debe tener entre {min} y {max} números.";

    public async Task<ReceptorConditionOptionsDto?> GetOptionsAsync(CancellationToken cancellationToken = default)
    {
        var catalog = await _catalog.GetAsync(cancellationToken);
        if (!catalog.Available)
            return null;
        var options = _options.CurrentValue;
        return new ReceptorConditionOptionsDto
        {
            Options = catalog.Options
                .Select(o => new ReceptorConditionOptionDto
                {
                    Key = o.Key,
                    Label = o.Label,
                    DocTipoLabel = ReceptorDocRules.DocTipoLabel(o.DocTipo) ?? string.Empty,
                })
                .ToList(),
            DefaultCondition = DefaultIfOffered(catalog, options),
            Dni = new ReceptorDniRulesDto { MinDigits = options.Dni.MinDigits, MaxDigits = options.Dni.MaxDigits },
            Source = catalog.Source,
        };
    }

    public async Task<ReceptorProfileDto> GetProfileAsync(Guid storeId, CancellationToken cancellationToken = default)
    {
        var options = _options.CurrentValue;
        var catalog = await _catalog.GetAsync(cancellationToken);
        var profile = await _repository.GetAsync(storeId, cancellationToken);
        var hasFailure = await _repository.HasPendingReceptorFailureAsync(storeId, cancellationToken);

        var dto = new ReceptorProfileDto
        {
            DefaultCondition = DefaultIfOffered(catalog, options),
            Version = profile?.Version ?? 0,
            HasPendingReceptorFailure = hasFailure,
            ReceptorRequeueEnabled = RequeueShipped,
        };

        if (profile?.ConditionKey is { Length: > 0 } key)
        {
            dto.Condition = key;
            var offered = catalog.Find(key);
            dto.ConditionLabel = offered?.Label ?? ReceptorDocRules.LabelFor(key);
            dto.DocTipoLabel = ReceptorDocRules.DocTipoLabel(offered?.DocTipo ?? profile.DocTipo);
            dto.DocNro = profile.DocNro;
            dto.Name = profile.Name;
            dto.IsComplete = ReceptorInvoiceReceiverResolver.IsComplete(profile, catalog, options);
        }
        else
        {
            dto.Prefill = BuildPrefill(profile, catalog);
        }

        return dto;
    }

    public async Task<ReceptorSaveResult> SaveAsync(
        Guid storeId,
        UpdateReceptorProfileRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var options = _options.CurrentValue;
        var catalog = await _catalog.GetAsync(cancellationToken);
        if (!catalog.Available)
            return new ReceptorSaveResult.OptionsUnavailable();

        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        var key = request.Condition?.Trim();
        var option = catalog.Find(key);
        if (option is null)
        {
            errors[ReceptorProfileErrorFields.Condition] =
                [string.IsNullOrEmpty(key) ? ConditionMissingMessage : ConditionNotOfferedMessage];
        }

        var docNro = ReceptorDocRules.NormalizeDocNro(request.DocNro);
        if (option is not null)
        {
            var docError = ValidateDocNro(option.DocTipo, docNro, options);
            if (docError is not null)
                errors[ReceptorProfileErrorFields.DocNro] = [docError];
        }
        else if (docNro.Length == 0)
        {
            errors[ReceptorProfileErrorFields.DocNro] = [DocEmptyMessage];
        }

        var name = request.Name?.Trim() ?? string.Empty;
        if (name.Length == 0)
            errors[ReceptorProfileErrorFields.Name] = [NameEmptyMessage];
        else if (name.Length > ReceptorDocRules.NameMaxLength)
            errors[ReceptorProfileErrorFields.Name] = [NameTooLongMessage];

        if (errors.Count > 0)
            return new ReceptorSaveResult.Invalid(errors);

        var now = _time.GetUtcNow().UtcDateTime;
        var current = await _repository.GetAsync(storeId, cancellationToken);
        if (current is null)
            return new ReceptorSaveResult.StoreNotFound();

        var saved = await _repository.TrySaveAsync(
            storeId,
            request.Version,
            new ReceptorProfileWrite(option!.Key, option.CondicionIvaReceptorId, option.DocTipo, docNro, name),
            now,
            cancellationToken);
        if (saved is null)
            return new ReceptorSaveResult.Conflict();

        _logger.LogInformation(
            "Receptor profile saved for store {StoreId} (condition {ConditionKey}, version {Version})",
            storeId,
            option.Key,
            saved);

        await PromoteNeedsReceptorHooksAsync(storeId, now, cancellationToken);

        return new ReceptorSaveResult.Ok(await GetProfileAsync(storeId, cancellationToken));
    }

    /// <summary>
    /// This build includes the §8.3 re-queue, so the profile reports <c>receptorRequeueEnabled=true</c>
    /// (SPEC AC-24: "the flag is true only in builds that include it"). Not configuration.
    /// </summary>
    public const bool RequeueShipped = true;

    /// <summary>
    /// After a committed complete save: CAS-promote each NeedsReceptor hook that is still inside
    /// the services CbteFch window (repeatable). Outside the window the hook stays NeedsReceptor
    /// with the shared <see cref="ManualReviewErrorCode"/> marker. A throw after the profile
    /// commit is logged and metered; the next save retries.
    /// </summary>
    private async Task PromoteNeedsReceptorHooksAsync(Guid storeId, DateTime now, CancellationToken cancellationToken)
    {
        try
        {
            var candidates = await _repository.ListRequeueCandidatesAsync(storeId, cancellationToken);
            foreach (var candidate in candidates)
            {
                if (await _repository.TryPromoteAsync(storeId, candidate.HookId, now, cancellationToken))
                {
                    _logger.LogInformation(
                        "Receptor promote: hook {HookId} (store {StoreId}) NeedsReceptor → Pending after receptor save",
                        candidate.HookId,
                        storeId);
                }
                else if (await _repository.TryFlagManualReviewAsync(
                             storeId, candidate.HookId, ManualReviewErrorCode, now, cancellationToken))
                {
                    _logger.LogWarning(
                        "Receptor promote: hook {HookId} (store {StoreId}) is outside the CbteFch window; flagged {Code} for manual review",
                        candidate.HookId,
                        storeId,
                        ManualReviewErrorCode);
                }
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            RequeueFailedCounter.Add(1);
            _logger.LogError(ex, "Receptor promote failed for store {StoreId}; the next save retries", storeId);
        }
    }

    private static string? ValidateDocNro(int docTipo, string docNro, BillingReceptorOptions options)
    {
        var isCuit = docTipo == ReceptorDocRules.DocTipoCuit;
        var isDni = docTipo == ReceptorDocRules.DocTipoDni;
        if (docNro.Length == 0)
            return isCuit ? CuitEmptyMessage : isDni ? DniEmptyMessage : DocEmptyMessage;
        if (ReceptorDocRules.IsValidDocNro(docTipo, docNro, options.Dni.MinDigits, options.Dni.MaxDigits))
            return null;
        return isCuit
            ? CuitInvalidMessage
            : isDni
                ? DniInvalidMessage(options.Dni.MinDigits, options.Dni.MaxDigits)
                : DocInvalidMessage;
    }

    private static string? DefaultIfOffered(ReceptorConditionCatalogResult catalog, BillingReceptorOptions options) =>
        catalog.Find(options.DefaultCondition)?.Key;

    /// <summary>
    /// SPEC §4 prefill precedence: a valid ticket CUIT + a ticket condition that is offered and
    /// identified by CUIT wins; otherwise only the legal name. Never counts as complete.
    /// </summary>
    private static ReceptorPrefillDto? BuildPrefill(ReceptorProfileSnapshot? profile, ReceptorConditionCatalogResult catalog)
    {
        if (profile is null)
            return null;
        var legalName = string.IsNullOrWhiteSpace(profile.TicketLegalName) ? null : profile.TicketLegalName.Trim();
        var offered = catalog.Find(profile.TicketIvaCondition);
        if (offered is not null
            && offered.DocTipo == ReceptorDocRules.DocTipoCuit
            && CuitRules.IsValid(profile.TicketCuit))
        {
            return new ReceptorPrefillDto
            {
                Condition = offered.Key,
                DocNro = CuitRules.Normalize(profile.TicketCuit!),
                Name = legalName,
            };
        }

        return legalName is null ? null : new ReceptorPrefillDto { Name = legalName };
    }
}
