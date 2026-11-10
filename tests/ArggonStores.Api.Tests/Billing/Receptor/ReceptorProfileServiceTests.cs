using System.Text.Json;
using ArggonStores.Api.Options;
using ArggonStores.Application.Billing.Invoicing;
using ArggonStores.Application.Billing.Receptor;
using ArggonStores.Shared.Billing;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace ArggonStores.Tests.Billing.Receptor;

/// <summary>
/// #974 receptor (task-974-receptor-doc-required, Designer SPEC rev 3 AC-17, AC-21..AC-24):
/// options source, allowlist, validation, fail-closed resolution and the once-only re-queue,
/// on in-memory fakes. HTTP + PostgreSQL coverage lives in <see cref="BillingReceptorApiPostgreSqlTests"/>.
/// </summary>
public class ReceptorProfileServiceTests
{
    private static readonly Guid StoreId = Guid.Parse("974e0001-0000-4000-8000-000000000001");

    // Distinctive fixture IDs (AC-23): never real ARCA values, never rendered.
    internal static List<ReceptorConditionSeedEntry> FixtureSeed() =>
    [
        new() { Key = ReceptorDocRules.Monotributo, CondicionIvaReceptorId = 91 },
        new() { Key = ReceptorDocRules.ResponsableInscripto, CondicionIvaReceptorId = 92 },
        new() { Key = ReceptorDocRules.Exento, CondicionIvaReceptorId = 93 },
        new() { Key = ReceptorDocRules.ConsumidorFinal, CondicionIvaReceptorId = 94 },
    ];

    private static readonly DateTime Now = new(2026, 11, 20, 15, 0, 0, DateTimeKind.Utc);

    private static (ReceptorProfileService Service, FakeReceptorRepository Repo, BillingReceptorOptions Options) NewHarness(
        Action<BillingReceptorOptions>? configure = null,
        IReceptorConditionSource? source = null)
    {
        var options = new BillingReceptorOptions { ConditionSeed = FixtureSeed() };
        configure?.Invoke(options);
        var monitor = new StaticOptionsMonitor<BillingReceptorOptions>(options);
        var repo = new FakeReceptorRepository();
        var catalog = new ReceptorConditionCatalog(source ?? new ConfigSeedReceptorConditionSource(monitor), monitor);
        var service = new ReceptorProfileService(
            repo,
            catalog,
            monitor,
            new FakeTimeProvider(Now),
            NullLogger<ReceptorProfileService>.Instance);
        return (service, repo, options);
    }

    private static UpdateReceptorProfileRequest Dni(string docNro = "12.345.678", int version = 0) => new()
    {
        Condition = ReceptorDocRules.ConsumidorFinal,
        DocNro = docNro,
        Name = "  Ana Pérez  ",
        Version = version,
    };

    [Fact]
    public async Task EmptySeed_NoAdapter_ServesEmptyList_NeverAHardCodedFallback()
    {
        // AC-21: fail-closed default until the contador signs the table.
        var (service, repo, _) = NewHarness(o => o.ConditionSeed = []);

        var options = await service.GetOptionsAsync();
        Assert.NotNull(options);
        Assert.Empty(options!.Options);
        Assert.Null(options.DefaultCondition);
        Assert.Equal("seed", options.Source);

        var save = await service.SaveAsync(StoreId, Dni());
        var invalid = Assert.IsType<ReceptorSaveResult.Invalid>(save);
        Assert.Contains(ReceptorProfileErrorFields.Condition, invalid.Errors.Keys);
        Assert.Equal(0, repo.SaveCalls);
    }

    [Fact]
    public void DefaultOptions_AreFailClosed_AndFlagsOff()
    {
        var defaults = new BillingReceptorOptions();
        Assert.Empty(defaults.ConditionSeed);
        Assert.Equal(ReceptorDocRules.ConsumidorFinal, defaults.DefaultCondition);
        Assert.Equal(7, defaults.Dni.MinDigits);
        Assert.Equal(8, defaults.Dni.MaxDigits);
        Assert.Equal(ReceptorDocRules.DocTipoCuit, defaults.ExentoDocTipo);
    }

    [Fact]
    public async Task Allowlist_DropsUnknownConditions_AndKeepsConfiguredOrder()
    {
        // AC-23: "IVA No Responsable" / "Sujeto No Categorizado" never reach the UI, even if the
        // ARCA list returns them (the live adapter maps unknown descriptions to unknown keys).
        var source = new ListSource(
        [
            new("NoResponsable", 31, "IVA No Responsable"),
            new("SujetoNoCategorizado", 37, "Sujeto No Categorizado"),
            new(ReceptorDocRules.ConsumidorFinal, 94, null),
            new(ReceptorDocRules.Monotributo, 91, null),
        ]);
        var (service, _, _) = NewHarness(
            o => o.SupportedConditions = [ReceptorDocRules.ConsumidorFinal, ReceptorDocRules.Monotributo, "NoResponsable"],
            source);

        var options = (await service.GetOptionsAsync())!;

        Assert.Equal(
            [ReceptorDocRules.ConsumidorFinal, ReceptorDocRules.Monotributo],
            options.Options.Select(o => o.Key).ToArray());
        Assert.Equal(["Consumidor final", "Responsable Monotributo"], options.Options.Select(o => o.Label).ToArray());
        Assert.Equal(["DNI", "CUIT"], options.Options.Select(o => o.DocTipoLabel).ToArray());
        Assert.DoesNotContain(options.Options, o => o.Label.Contains("No Responsable", StringComparison.Ordinal));
        Assert.DoesNotContain(options.Options, o => o.Label.Contains("No Categorizado", StringComparison.Ordinal));
    }

    [Fact]
    public async Task SourceUnavailable_OptionsNull_SaveIsOptionsUnavailable()
    {
        var (service, repo, _) = NewHarness(source: new UnavailableSource());
        Assert.Null(await service.GetOptionsAsync());
        Assert.IsType<ReceptorSaveResult.OptionsUnavailable>(await service.SaveAsync(StoreId, Dni()));
        Assert.Equal(0, repo.SaveCalls);
    }

    [Fact]
    public async Task ExentoDocTipo_ComesFromConfig_NotCode()
    {
        var (service, _, _) = NewHarness(o => o.ExentoDocTipo = ReceptorDocRules.DocTipoDni);
        var options = (await service.GetOptionsAsync())!;
        Assert.Equal("DNI", options.Options.Single(o => o.Key == ReceptorDocRules.Exento).DocTipoLabel);
    }

    [Fact]
    public async Task OptionsAndProfileJson_NeverCarryCondicionIvaReceptorId()
    {
        // AC-23: the API keeps the IDs server-side.
        var (service, repo, _) = NewHarness();
        Assert.IsType<ReceptorSaveResult.Ok>(await service.SaveAsync(StoreId, Dni()));

        var optionsJson = JsonSerializer.Serialize(await service.GetOptionsAsync(), JsonSerializerOptions.Web);
        var profileJson = JsonSerializer.Serialize(await service.GetProfileAsync(StoreId), JsonSerializerOptions.Web);

        foreach (var json in new[] { optionsJson, profileJson })
        {
            Assert.DoesNotContain("condicionIvaReceptorId", json, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("condicionIva", json, StringComparison.OrdinalIgnoreCase);
            foreach (var id in new[] { "91", "92", "93", "94" })
                Assert.DoesNotContain($":{id}", json, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Save_InvalidCuitCheckDigit_Returns400Field_DocNro()
    {
        // AC-17 / AC-5: 20-12345678-0 has a bad check digit.
        var (service, repo, _) = NewHarness();
        var result = await service.SaveAsync(StoreId, new UpdateReceptorProfileRequest
        {
            Condition = ReceptorDocRules.Monotributo,
            DocNro = "20-12345678-0",
            Name = "Kiosco SA",
        });

        var invalid = Assert.IsType<ReceptorSaveResult.Invalid>(result);
        Assert.Equal(
            "El CUIT debe tener 11 dígitos y un dígito verificador válido.",
            Assert.Single(invalid.Errors[ReceptorProfileErrorFields.DocNro]));
        Assert.Equal(0, repo.SaveCalls);
    }

    [Fact]
    public async Task Save_ValidCuitWithDashes_StoresBareDigits_AndIsComplete()
    {
        var (service, repo, _) = NewHarness();
        var result = await service.SaveAsync(StoreId, new UpdateReceptorProfileRequest
        {
            Condition = ReceptorDocRules.Monotributo,
            DocNro = "20-12345678-6",
            Name = "Kiosco SA",
        });

        var ok = Assert.IsType<ReceptorSaveResult.Ok>(result);
        Assert.Equal("20123456786", repo.Snapshot.DocNro);
        Assert.Equal(ReceptorDocRules.DocTipoCuit, repo.Snapshot.DocTipo);
        Assert.Equal(91, repo.Snapshot.CondicionIvaId);
        Assert.True(ok.Profile.IsComplete);
        Assert.Equal("CUIT", ok.Profile.DocTipoLabel);
        Assert.Equal(1, ok.Profile.Version);
    }

    [Theory]
    [InlineData(7, 8, "123456", "El DNI debe tener entre 7 y 8 números.")]
    [InlineData(8, 8, "1234567", "El DNI debe tener 8 números.")]
    [InlineData(7, 8, "00000000", "El DNI debe tener entre 7 y 8 números.")]
    public async Task Save_DniRules_AreConfigurable(int min, int max, string docNro, string expected)
    {
        // AC-6: the message is built from the configured bounds.
        var (service, _, _) = NewHarness(o => o.Dni = new ReceptorDniOptions { MinDigits = min, MaxDigits = max });
        var invalid = Assert.IsType<ReceptorSaveResult.Invalid>(await service.SaveAsync(StoreId, Dni(docNro)));
        Assert.Equal(expected, Assert.Single(invalid.Errors[ReceptorProfileErrorFields.DocNro]));
    }

    [Fact]
    public async Task Save_DniWithDots_StoresBareDigits_DocTipo96_TrimmedName()
    {
        var (service, repo, _) = NewHarness();
        var ok = Assert.IsType<ReceptorSaveResult.Ok>(await service.SaveAsync(StoreId, Dni("12.345.678")));
        Assert.Equal("12345678", repo.Snapshot.DocNro);
        Assert.Equal(ReceptorDocRules.DocTipoDni, repo.Snapshot.DocTipo);
        Assert.Equal("Ana Pérez", repo.Snapshot.Name);
        Assert.Equal("DNI", ok.Profile.DocTipoLabel);
        Assert.True(ok.Profile.IsComplete);
    }

    [Fact]
    public async Task Save_AllEmpty_ReportsEveryField()
    {
        var (service, _, _) = NewHarness();
        var invalid = Assert.IsType<ReceptorSaveResult.Invalid>(
            await service.SaveAsync(StoreId, new UpdateReceptorProfileRequest()));
        Assert.Equal("Elegí tu condición frente al IVA.", invalid.Errors[ReceptorProfileErrorFields.Condition].Single());
        Assert.Contains(ReceptorProfileErrorFields.DocNro, invalid.Errors.Keys);
        Assert.Equal("Ingresá tu nombre o razón social.", invalid.Errors[ReceptorProfileErrorFields.Name].Single());
    }

    [Fact]
    public async Task Save_NameTooLong_IsRejected()
    {
        var (service, _, _) = NewHarness();
        var request = Dni();
        request.Name = new string('a', 201);
        var invalid = Assert.IsType<ReceptorSaveResult.Invalid>(await service.SaveAsync(StoreId, request));
        Assert.Equal(
            "El nombre o razón social puede tener hasta 200 caracteres.",
            invalid.Errors[ReceptorProfileErrorFields.Name].Single());
    }

    [Fact]
    public async Task Save_StaleVersion_IsConflict()
    {
        var (service, repo, _) = NewHarness();
        Assert.IsType<ReceptorSaveResult.Ok>(await service.SaveAsync(StoreId, Dni(version: 0)));
        Assert.IsType<ReceptorSaveResult.Conflict>(await service.SaveAsync(StoreId, Dni(version: 0)));
        Assert.Equal(1, repo.Snapshot.Version);
    }

    [Fact]
    public async Task SavedKeyNoLongerOffered_IsIncomplete_AndWorkerResolverFailsClosed()
    {
        // AC-22: profile key=Exento, options lacking Exento.
        var (service, repo, options) = NewHarness(o => o.SupportedConditions =
            [ReceptorDocRules.Monotributo, ReceptorDocRules.ConsumidorFinal]);
        repo.Snapshot = repo.Snapshot with
        {
            ConditionKey = ReceptorDocRules.Exento,
            CondicionIvaId = 93,
            DocTipo = ReceptorDocRules.DocTipoCuit,
            DocNro = "20123456786",
            Name = "Exenta SA",
            Version = 1,
        };

        var profile = await service.GetProfileAsync(StoreId);
        Assert.False(profile.IsComplete);
        Assert.Equal(ReceptorDocRules.Exento, profile.Condition);

        var catalog = await new ReceptorConditionCatalog(
            new ConfigSeedReceptorConditionSource(new StaticOptionsMonitor<BillingReceptorOptions>(options)),
            new StaticOptionsMonitor<BillingReceptorOptions>(options)).GetAsync();
        Assert.Null(ReceptorInvoiceReceiverResolver.Resolve(repo.Snapshot, catalog, options));
    }

    [Fact]
    public async Task Resolver_DniProfile_BuildsDocTipo96_WithResolvedConditionId()
    {
        // AC-17: a DNI profile does not fail; the ID is re-resolved at issue time.
        var options = new BillingReceptorOptions { ConditionSeed = FixtureSeed() };
        var monitor = new StaticOptionsMonitor<BillingReceptorOptions>(options);
        var catalog = await new ReceptorConditionCatalog(new ConfigSeedReceptorConditionSource(monitor), monitor).GetAsync();
        var snapshot = new ReceptorProfileSnapshot(
            ReceptorDocRules.ConsumidorFinal, 1, ReceptorDocRules.DocTipoDni, "12345678", "Ana Pérez", 1, null, null, null);

        var receiver = ReceptorInvoiceReceiverResolver.Resolve(snapshot, catalog, options);

        Assert.NotNull(receiver);
        Assert.Equal("96", receiver!.DocTipo);
        Assert.Equal("12345678", receiver.DocNro);
        Assert.Equal(94, receiver.CondicionIvaReceptorId); // current source wins over the saved 1
        Assert.Equal(ReceptorDocRules.ConsumidorFinal, receiver.IvaCondition);
    }

    [Fact]
    public async Task Resolver_EmptySeed_FailsClosed_EvenWithSavedProfile()
    {
        var options = new BillingReceptorOptions();
        var monitor = new StaticOptionsMonitor<BillingReceptorOptions>(options);
        var catalog = await new ReceptorConditionCatalog(new ConfigSeedReceptorConditionSource(monitor), monitor).GetAsync();
        var snapshot = new ReceptorProfileSnapshot(
            ReceptorDocRules.Monotributo, 91, 80, "20123456786", "Kiosco SA", 3, null, null, null);
        Assert.Null(ReceptorInvoiceReceiverResolver.Resolve(snapshot, catalog, options));
    }

    [Fact]
    public async Task Prefill_FromValidTicketCuitAndOfferedCondition_NotComplete()
    {
        // AC-3: prefill never counts as complete.
        var (service, repo, _) = NewHarness();
        repo.Snapshot = repo.Snapshot with
        {
            TicketCuit = "20123456786",
            TicketIvaCondition = "Monotributo",
            TicketLegalName = "Kiosco SA",
        };

        var profile = await service.GetProfileAsync(StoreId);

        Assert.False(profile.IsComplete);
        Assert.Null(profile.Condition);
        Assert.Equal(ReceptorDocRules.Monotributo, profile.Prefill!.Condition);
        Assert.Equal("20123456786", profile.Prefill.DocNro);
        Assert.Equal("Kiosco SA", profile.Prefill.Name);
    }

    [Theory]
    [InlineData("NoResponsable", "20123456786")]
    [InlineData("Monotributo", "20123456780")]
    public async Task Prefill_TicketNotUsable_OnlyLegalName(string ticketCondition, string ticketCuit)
    {
        var (service, repo, _) = NewHarness();
        repo.Snapshot = repo.Snapshot with
        {
            TicketCuit = ticketCuit,
            TicketIvaCondition = ticketCondition,
            TicketLegalName = "Kiosco SA",
        };

        var profile = await service.GetProfileAsync(StoreId);

        Assert.Null(profile.Prefill!.Condition);
        Assert.Null(profile.Prefill.DocNro);
        Assert.Equal("Kiosco SA", profile.Prefill.Name);
        Assert.Equal(ReceptorDocRules.ConsumidorFinal, profile.DefaultCondition);
    }

    [Fact]
    public async Task InvalidSave_NeverRequeues()
    {
        var (service, repo, _) = NewHarness();
        repo.AddNeedsReceptorHook(Now.AddDays(-1));

        Assert.IsType<ReceptorSaveResult.Invalid>(await service.SaveAsync(StoreId, new UpdateReceptorProfileRequest
        {
            Condition = ReceptorDocRules.ConsumidorFinal,
            DocNro = "12",
            Name = "Ana",
        }));

        Assert.Equal(0, repo.RequeueListCalls);
        Assert.Equal(0, repo.RequeueCalls);
    }

    [Fact]
    public async Task ValidSave_InWindowPromoted_OutOfWindowFlagged_SecondSavePromotesAgain()
    {
        // Promotion is repeatable while the hook is still NeedsReceptor and inside the window.
        var (service, repo, _) = NewHarness();
        var inside = repo.AddNeedsReceptorHook(Now.AddDays(-3));
        var outside = repo.AddNeedsReceptorHook(Now.AddDays(-40));

        var ok = Assert.IsType<ReceptorSaveResult.Ok>(await service.SaveAsync(StoreId, Dni()));

        Assert.True(ok.Profile.ReceptorRequeueEnabled);
        Assert.Equal("Pending", repo.Hooks[inside].Status);
        Assert.Null(repo.Hooks[inside].Code);
        Assert.Equal("NeedsReceptor", repo.Hooks[outside].Status);
        Assert.Equal(ReceptorProfileService.ManualReviewErrorCode, repo.Hooks[outside].Code);
        Assert.False(ok.Profile.HasPendingReceptorFailure); // Designer N1: out-of-window is not fail-closed

        // The worker finds the profile incomplete again and parks NeedsReceptor: a later save
        // must promote the in-window hook again (not a one-shot).
        repo.Hooks[inside] = repo.Hooks[inside] with
        {
            Status = "NeedsReceptor",
            Code = PlatformSubscriptionInvoiceProcessor.ErrorReceiverCuitMissing,
        };
        Assert.IsType<ReceptorSaveResult.Ok>(await service.SaveAsync(StoreId, Dni(version: 1)));
        Assert.Equal("Pending", repo.Hooks[inside].Status);
        Assert.Equal(2, repo.RequeueCalls);
        Assert.Equal(1, repo.ManualReviewCalls); // L2: already flagged out-of-window hook is not re-flagged
    }

    [Fact]
    public void CbteFchWindow_UsesArtDate_UtcMidnightEdge()
    {
        // 2026-11-10 02:30 UTC is still 2026-11-09 23:30 ART. The issue date and the window
        // must use ART, not the UTC calendar date (Legal C1 / board leaf task-1260-cbtefch-art-date).
        var createdUtc = new DateTime(2026, 11, 10, 2, 30, 0, DateTimeKind.Utc);
        var nowUtc = new DateTime(2026, 11, 20, 3, 30, 0, DateTimeKind.Utc);
        Assert.Equal(new DateOnly(2026, 11, 9), PlatformCbteFchWindow.ToIssueDate(createdUtc));
        Assert.NotEqual(DateOnly.FromDateTime(createdUtc), PlatformCbteFchWindow.ToIssueDate(createdUtc));
        // 2026-11-20 03:30 UTC is 2026-11-20 00:30 ART. 9 Nov ART → 20 Nov ART is 11 days, outside ±10.
        Assert.False(PlatformCbteFchWindow.IsWithin(PlatformFacturaCMoney.ConceptoServicios, createdUtc, nowUtc));
        // UTC date would have been 10 Nov → 20 Nov = 10 days, incorrectly inside.
        Assert.True(PlatformFacturaCBusinessDate.IsWithinServiceWindow(DateOnly.FromDateTime(createdUtc), nowUtc, 10));
    }

    [Fact]
    public void ResolveIssueDate_BumpsToLastAuthorized_WhenInsideWindow_ElseNull()
    {
        var hookCreated = new DateTime(2026, 11, 10, 15, 0, 0, DateTimeKind.Utc); // 10 Nov ART
        var now = new DateTime(2026, 11, 18, 15, 0, 0, DateTimeKind.Utc);
        var lastAuth = new DateOnly(2026, 11, 12);
        Assert.Equal(lastAuth, PlatformCbteFchWindow.ResolveIssueDate(hookCreated, lastAuth, now));

        var lastAuthTooOld = new DateOnly(2026, 11, 1);
        // max(10 Nov, 1 Nov) = 10 Nov, and 10→18 is 8 days, inside. Still 10 Nov.
        Assert.Equal(new DateOnly(2026, 11, 10), PlatformCbteFchWindow.ResolveIssueDate(hookCreated, lastAuthTooOld, now));

        var nowLate = new DateTime(2026, 11, 22, 15, 0, 0, DateTimeKind.Utc);
        // max(10 Nov, 12 Nov) = 12 Nov; 12→22 is 10 days, inside.
        Assert.Equal(lastAuth, PlatformCbteFchWindow.ResolveIssueDate(hookCreated, lastAuth, nowLate));
        var nowTooLate = new DateTime(2026, 11, 23, 15, 0, 0, DateTimeKind.Utc);
        // 12→23 is 11 days, park.
        Assert.Null(PlatformCbteFchWindow.ResolveIssueDate(hookCreated, lastAuth, nowTooLate));
    }

    [Fact]
    public void CbteFchWindow_ServicesTenDays_GoodsFiveDays()
    {
        Assert.Equal(10, PlatformCbteFchWindow.DaysFor(PlatformFacturaCMoney.ConceptoServicios));
        Assert.Equal(5, PlatformCbteFchWindow.DaysFor(PlatformCbteFchWindow.ConceptoProductos));
        Assert.True(PlatformCbteFchWindow.IsWithin(2, Now.AddDays(-10), Now));
        Assert.False(PlatformCbteFchWindow.IsWithin(2, Now.AddDays(-11), Now));
        Assert.True(PlatformCbteFchWindow.IsWithin(1, Now.AddDays(-5), Now));
        Assert.False(PlatformCbteFchWindow.IsWithin(1, Now.AddDays(-6), Now));
    }

    [Theory]
    [InlineData(0, 8, false)]
    [InlineData(9, 8, false)]
    [InlineData(7, 12, false)]
    [InlineData(7, 8, true)]
    public void Validator_DniBounds(int min, int max, bool ok)
    {
        var options = new BillingReceptorOptions { Dni = new ReceptorDniOptions { MinDigits = min, MaxDigits = max } };
        Assert.Equal(ok, new BillingReceptorOptionsValidator().Validate(null, options).Succeeded);
    }

    [Fact]
    public void Validator_RejectsUnknownKeys_DuplicateIds_AndBadExentoDocTipo()
    {
        var validator = new BillingReceptorOptionsValidator();
        Assert.True(validator.Validate(null, new BillingReceptorOptions()).Succeeded); // empty seed is valid
        Assert.True(validator.Validate(null, new BillingReceptorOptions { ConditionSeed = FixtureSeed() }).Succeeded);
        Assert.False(validator.Validate(null, new BillingReceptorOptions
        {
            ConditionSeed = [new() { Key = "NoResponsable", CondicionIvaReceptorId = 7 }],
        }).Succeeded);
        Assert.False(validator.Validate(null, new BillingReceptorOptions
        {
            ConditionSeed =
            [
                new() { Key = ReceptorDocRules.Monotributo, CondicionIvaReceptorId = 6 },
                new() { Key = ReceptorDocRules.Exento, CondicionIvaReceptorId = 6 },
            ],
        }).Succeeded);
        Assert.False(validator.Validate(null, new BillingReceptorOptions { ExentoDocTipo = 99 }).Succeeded);
        Assert.False(validator.Validate(null, new BillingReceptorOptions { ExentoDocTipo = 86 }).Succeeded);
        Assert.False(validator.Validate(null, new BillingReceptorOptions { ExentoDocTipo = 87 }).Succeeded);
        Assert.False(validator.Validate(null, new BillingReceptorOptions { SupportedConditions = ["NoResponsable"] }).Succeeded);
    }

    private sealed class ListSource(IReadOnlyList<ReceptorConditionSourceEntry> entries) : IReceptorConditionSource
    {
        public Task<ReceptorConditionSourceResult> GetConditionsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new ReceptorConditionSourceResult(true, "arca", entries));
    }

    private sealed class UnavailableSource : IReceptorConditionSource
    {
        public Task<ReceptorConditionSourceResult> GetConditionsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(ReceptorConditionSourceResult.Unavailable);
    }

    internal sealed class StaticOptionsMonitor<T>(T value) : IOptionsMonitor<T>
    {
        public T CurrentValue => value;
        public T Get(string? name) => value;
        public IDisposable? OnChange(Action<T, string?> listener) => null;
    }

    internal sealed record FakeHook(DateTime CreatedAt, string Status, string? Code, DateTime? RequeuedAt, Guid StoreId);

    /// <summary>Mirrors the SQL guards of <c>ReceptorProfileRepository</c> (version check, once-only re-queue).</summary>
    internal sealed class FakeReceptorRepository : IReceptorProfileRepository
    {
        public ReceptorProfileSnapshot Snapshot { get; set; } =
            new(null, null, null, null, null, 0, null, null, null);
        public Dictionary<Guid, FakeHook> Hooks { get; } = [];
        public int SaveCalls { get; private set; }
        public int RequeueListCalls { get; private set; }
        public int RequeueCalls { get; private set; }
        public int ManualReviewCalls { get; private set; }

        public Guid StoreId { get; set; } = ReceptorProfileServiceTests.StoreId;
        public Guid OtherStoreId { get; } = Guid.NewGuid();

        public Guid AddNeedsReceptorHook(DateTime createdAt, Guid? storeId = null)
        {
            var id = Guid.NewGuid();
            Hooks[id] = new FakeHook(createdAt, "NeedsReceptor", PlatformSubscriptionInvoiceProcessor.ErrorReceiverCuitMissing, null, storeId ?? StoreId);
            return id;
        }

        public Task<ReceptorProfileSnapshot?> GetAsync(Guid storeId, CancellationToken cancellationToken = default) =>
            Task.FromResult<ReceptorProfileSnapshot?>(Snapshot);

        public Task<int?> TrySaveAsync(Guid storeId, int expectedVersion, ReceptorProfileWrite write, DateTime utcNow, CancellationToken cancellationToken = default)
        {
            SaveCalls++;
            if (Snapshot.Version != expectedVersion)
                return Task.FromResult<int?>(null);
            Snapshot = Snapshot with
            {
                ConditionKey = write.ConditionKey,
                CondicionIvaId = write.CondicionIvaId,
                DocTipo = write.DocTipo,
                DocNro = write.DocNro,
                Name = write.Name,
                Version = expectedVersion + 1,
            };
            return Task.FromResult<int?>(Snapshot.Version);
        }

        public Task<bool> HasPendingReceptorFailureAsync(Guid storeId, CancellationToken cancellationToken = default) =>
            Task.FromResult(Hooks.Values.Any(h =>
                h.StoreId == storeId
                && h.Status == "NeedsReceptor"
                && h.Code == PlatformSubscriptionInvoiceProcessor.ErrorReceiverCuitMissing));

        public Task<IReadOnlyList<ReceptorRequeueCandidate>> ListRequeueCandidatesAsync(Guid storeId, CancellationToken cancellationToken = default)
        {
            RequeueListCalls++;
            IReadOnlyList<ReceptorRequeueCandidate> list = Hooks
                .Where(h => h.Value.StoreId == storeId && h.Value.Status == "NeedsReceptor")
                .Select(h => new ReceptorRequeueCandidate(h.Key, h.Value.CreatedAt))
                .ToList();
            return Task.FromResult(list);
        }

        public Task<bool> TryPromoteAsync(Guid storeId, Guid hookId, DateTime utcNow, CancellationToken cancellationToken = default)
        {
            if (!Hooks.TryGetValue(hookId, out var hook)
                || hook.StoreId != storeId
                || hook.Status != "NeedsReceptor"
                || !PlatformCbteFchWindow.IsWithin(PlatformFacturaCMoney.ConceptoServicios, hook.CreatedAt, utcNow))
                return Task.FromResult(false);
            RequeueCalls++;
            Hooks[hookId] = hook with { Status = "Pending", Code = null, RequeuedAt = utcNow };
            return Task.FromResult(true);
        }

        public Task<bool> TryFlagManualReviewAsync(Guid storeId, Guid hookId, string manualReviewCode, DateTime utcNow, CancellationToken cancellationToken = default)
        {
            if (!Hooks.TryGetValue(hookId, out var hook)
                || hook.StoreId != storeId
                || hook.Status != "NeedsReceptor"
                || hook.Code == manualReviewCode)
                return Task.FromResult(false);
            ManualReviewCalls++;
            Hooks[hookId] = hook with { Code = manualReviewCode, RequeuedAt = utcNow };
            return Task.FromResult(true);
        }
    }
}
