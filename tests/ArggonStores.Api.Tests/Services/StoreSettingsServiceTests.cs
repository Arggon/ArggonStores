using ArggonStores.Application.Common;
using ArggonStores.Application.Stores;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Shared.Store;
using ErrorOr;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace ArggonStores.Tests.Services;

public class StoreSettingsServiceTests
{
    private static StoreSettingsService CreateService(
        out Mock<IStoreSettingsRepository> repository,
        out Mock<IUnitOfWork> unitOfWork,
        out Mock<IDbExceptionInspector> inspector)
    {
        return CreateService(out repository, out unitOfWork, out inspector, out _);
    }

    private static StoreSettingsService CreateService(
        out Mock<IStoreSettingsRepository> repository,
        out Mock<IUnitOfWork> unitOfWork,
        out Mock<IDbExceptionInspector> inspector,
        out Mock<IStoreCredentialProtector> protector)
    {
        repository = new Mock<IStoreSettingsRepository>();
        unitOfWork = new Mock<IUnitOfWork>();
        inspector = new Mock<IDbExceptionInspector>();
        protector = new Mock<IStoreCredentialProtector>();

        return new StoreSettingsService(
            repository.Object,
            unitOfWork.Object,
            inspector.Object,
            protector.Object,
            NullLogger<StoreSettingsService>.Instance);
    }

    [Fact]
    public async Task GetOrEnsure_WhenMissing_CreatesWithDefaultsAndReturnsDto()
    {
        var service = CreateService(out var repository, out var unitOfWork, out _);
        var storeId = Guid.NewGuid();

        StoreSettings? added = null;
        repository
            .Setup(r => r.GetByStoreIdAsync(storeId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((StoreSettings?)null);
        repository
            .Setup(r => r.AddAsync(It.IsAny<StoreSettings>(), It.IsAny<CancellationToken>()))
            .Callback<StoreSettings, CancellationToken>((s, _) => added = s)
            .Returns(Task.CompletedTask);

        var result = await service.GetOrEnsureAsync(storeId);

        Assert.False(result.IsError);
        Assert.NotNull(added);
        Assert.Equal(storeId, added.StoreId);
        Assert.True(added.RequireIndependentApprover);
        Assert.Null(added.Timezone);
        Assert.True(result.Value.RequireIndependentApprover);
        Assert.Null(result.Value.Timezone);
        repository.Verify(r => r.AddAsync(It.IsAny<StoreSettings>(), It.IsAny<CancellationToken>()), Times.Once);
        unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task GetOrEnsure_WhenExists_ReturnsExisting()
    {
        var service = CreateService(out var repository, out _, out _);
        var storeId = Guid.NewGuid();
        var existing = new StoreSettings(Guid.NewGuid(), storeId);
        existing.UpdateRequireIndependentApprover(false);

        repository
            .Setup(r => r.GetByStoreIdAsync(storeId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(existing);

        var result = await service.GetOrEnsureAsync(storeId);

        Assert.False(result.IsError);
        Assert.False(result.Value.RequireIndependentApprover);
        repository.Verify(r => r.AddAsync(It.IsAny<StoreSettings>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GetOrEnsure_WhenUniqueViolation_ReturnsExistingRow()
    {
        var service = CreateService(out var repository, out var unitOfWork, out var inspector);
        var storeId = Guid.NewGuid();
        var existing = new StoreSettings(Guid.NewGuid(), storeId);

        repository
            .SetupSequence(r => r.GetByStoreIdAsync(storeId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((StoreSettings?)null)
            .ReturnsAsync(existing);
        unitOfWork
            .Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new DbUpdateException("Save failed"));
        inspector
            .Setup(i => i.IsUniqueViolation(It.IsAny<DbUpdateException>()))
            .Returns(true);

        var result = await service.GetOrEnsureAsync(storeId);

        Assert.False(result.IsError);
        Assert.Equal(existing.StoreId, result.Value.StoreId);
        Assert.True(result.Value.RequireIndependentApprover);
    }

    [Fact]
    public async Task GetOrEnsure_WhenForeignKeyViolation_ReturnsNotFound()
    {
        var service = CreateService(out var repository, out var unitOfWork, out var inspector);
        var storeId = Guid.NewGuid();

        repository
            .Setup(r => r.GetByStoreIdAsync(storeId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((StoreSettings?)null);
        unitOfWork
            .Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new DbUpdateException("Save failed"));
        inspector
            .Setup(i => i.IsForeignKeyViolation(It.IsAny<DbUpdateException>()))
            .Returns(true);

        var result = await service.GetOrEnsureAsync(storeId);

        Assert.True(result.IsError);
        Assert.Equal(ErrorType.NotFound, result.FirstError.Type);
    }

    [Fact]
    public async Task Update_WhenSettingsMissing_ReturnsNotFound()
    {
        var service = CreateService(out var repository, out _, out _);
        var storeId = Guid.NewGuid();

        repository
            .Setup(r => r.GetByStoreIdAsync(storeId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((StoreSettings?)null);

        var result = await service.UpdateAsync(storeId, new UpdateStoreSettingsRequest { RequireIndependentApprover = false });

        Assert.True(result.IsError);
        Assert.Equal(ErrorType.NotFound, result.FirstError.Type);
    }

    [Fact]
    public async Task Update_PersistsChangedValue()
    {
        var service = CreateService(out var repository, out var unitOfWork, out _);
        var storeId = Guid.NewGuid();
        var existing = new StoreSettings(Guid.NewGuid(), storeId);

        repository
            .Setup(r => r.GetByStoreIdAsync(storeId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(existing);

        var result = await service.UpdateAsync(storeId, new UpdateStoreSettingsRequest { RequireIndependentApprover = false });

        Assert.False(result.IsError);
        Assert.False(existing.RequireIndependentApprover);
        Assert.False(result.Value.RequireIndependentApprover);
        repository.Verify(r => r.Update(existing), Times.Once);
        unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Update_WhenConcurrencyConflict_ReturnsConflict()
    {
        var service = CreateService(out var repository, out var unitOfWork, out _);
        var storeId = Guid.NewGuid();
        var existing = new StoreSettings(Guid.NewGuid(), storeId);

        repository
            .Setup(r => r.GetByStoreIdAsync(storeId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(existing);
        unitOfWork
            .Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new DbUpdateConcurrencyException("Concurrency conflict"));

        var result = await service.UpdateAsync(storeId, new UpdateStoreSettingsRequest { RequireIndependentApprover = false });

        Assert.True(result.IsError);
        Assert.Equal(ErrorType.Conflict, result.FirstError.Type);
    }

    // ── MercadoPago credential round-trips (spec store-mercadopago-credentials) ──

    private static StoreSettings BuildConfiguredSettings(Guid storeId)
    {
        var settings = new StoreSettings(Guid.NewGuid(), storeId);
        settings.UpdateMercadoPagoCredentials(
            enabled: true,
            accessTokenEncrypted: "enc:existing-access-token",
            publicKey: "APP_USR-PUBLIC_KEY_ABCD1234",
            webhookSecretEncrypted: "enc:existing-webhook-secret",
            mode: "prod",
            collectorId: "123456789",
            userId: "987654321",
            refreshTokenEncrypted: null);
        return settings;
    }

    [Fact]
    public async Task GetOrEnsure_WhenCredentialsConfigured_ReturnsMaskedStateNeverPlaintext()
    {
        var service = CreateService(out var repository, out _, out _);
        var storeId = Guid.NewGuid();
        var existing = BuildConfiguredSettings(storeId);

        repository
            .Setup(r => r.GetByStoreIdAsync(storeId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(existing);

        var result = await service.GetOrEnsureAsync(storeId);

        Assert.False(result.IsError);
        var dto = result.Value;
        Assert.True(dto.MercadoPagoConfigured);
        Assert.True(dto.MercadoPagoEnabled);
        Assert.Equal("prod", dto.MercadoPagoMode);
        Assert.Equal("••••1234", dto.MercadoPagoPublicKeyMasked);
        Assert.DoesNotContain("APP_USR-PUBLIC_KEY_ABCD1234", dto.MercadoPagoPublicKeyMasked);
        // The DTO has no plaintext secret property at all — the masked public key is the
        // only credential-bearing field exposed to clients.
        Assert.DoesNotContain("existing-access-token", dto.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetOrEnsure_WhenNotConfigured_ReturnsConfiguredFalseWithEmptyMask()
    {
        var service = CreateService(out var repository, out _, out _);
        var storeId = Guid.NewGuid();
        var existing = new StoreSettings(Guid.NewGuid(), storeId);

        repository
            .Setup(r => r.GetByStoreIdAsync(storeId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(existing);

        var result = await service.GetOrEnsureAsync(storeId);

        Assert.False(result.IsError);
        Assert.False(result.Value.MercadoPagoConfigured);
        Assert.Equal(string.Empty, result.Value.MercadoPagoPublicKeyMasked);
    }

    [Fact]
    public async Task Update_WithNewCredentials_EncryptsAndPersists()
    {
        var service = CreateService(out var repository, out var unitOfWork, out _, out var protector);
        var storeId = Guid.NewGuid();
        var existing = new StoreSettings(Guid.NewGuid(), storeId);

        protector
            .Setup(p => p.EncryptAsync("tok-123", It.IsAny<CancellationToken>()))
            .ReturnsAsync("enc:tok-123");
        protector
            .Setup(p => p.EncryptAsync("sec-456", It.IsAny<CancellationToken>()))
            .ReturnsAsync("enc:sec-456");

        repository
            .Setup(r => r.GetByStoreIdAsync(storeId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(existing);

        var result = await service.UpdateAsync(storeId, new UpdateStoreSettingsRequest
        {
            RequireIndependentApprover = true,
            MercadoPagoEnabled = true,
            MercadoPagoAccessToken = "tok-123",
            MercadoPagoPublicKey = "APP_USR-PUBLIC_KEY_ABCD1234",
            MercadoPagoWebhookSecret = "sec-456",
            MercadoPagoMode = "sandbox"
        });

        Assert.False(result.IsError);
        Assert.True(existing.MercadoPagoEnabled);
        Assert.Equal("enc:tok-123", existing.MercadoPagoAccessTokenEncrypted);
        Assert.Equal("APP_USR-PUBLIC_KEY_ABCD1234", existing.MercadoPagoPublicKey);
        Assert.Equal("enc:sec-456", existing.MercadoPagoWebhookSecretEncrypted);
        Assert.Equal("sandbox", existing.MercadoPagoMode);
        Assert.Equal("••••1234", result.Value.MercadoPagoPublicKeyMasked);
        protector.Verify(p => p.EncryptAsync("tok-123", It.IsAny<CancellationToken>()), Times.Once);
        protector.Verify(p => p.EncryptAsync("sec-456", It.IsAny<CancellationToken>()), Times.Once);
        unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Update_WithEmptyCredentialFields_IsNoOp_KeepsExistingEncryptedValues()
    {
        var service = CreateService(out var repository, out _, out _, out var protector);
        var storeId = Guid.NewGuid();
        var existing = BuildConfiguredSettings(storeId);

        repository
            .Setup(r => r.GetByStoreIdAsync(storeId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(existing);

        var result = await service.UpdateAsync(storeId, new UpdateStoreSettingsRequest
        {
            RequireIndependentApprover = false
            // all MercadoPago fields left empty/null => unchanged
        });

        Assert.False(result.IsError);
        Assert.Equal("enc:existing-access-token", existing.MercadoPagoAccessTokenEncrypted);
        Assert.Equal("APP_USR-PUBLIC_KEY_ABCD1234", existing.MercadoPagoPublicKey);
        Assert.Equal("enc:existing-webhook-secret", existing.MercadoPagoWebhookSecretEncrypted);
        Assert.Equal("prod", existing.MercadoPagoMode);
        Assert.True(existing.MercadoPagoEnabled);
        Assert.True(result.Value.MercadoPagoConfigured);
        protector.Verify(p => p.EncryptAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Update_WithMaskedCredentialValues_TreatedAsUnchanged()
    {
        var service = CreateService(out var repository, out _, out _, out var protector);
        var storeId = Guid.NewGuid();
        var existing = BuildConfiguredSettings(storeId);

        repository
            .Setup(r => r.GetByStoreIdAsync(storeId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(existing);

        // The panel echoes the masked values back; the service must treat them as
        // "unchanged" so it never re-encrypts a masked value as a new secret.
        var result = await service.UpdateAsync(storeId, new UpdateStoreSettingsRequest
        {
            RequireIndependentApprover = true,
            MercadoPagoEnabled = true,
            MercadoPagoAccessToken = "••••1234",
            MercadoPagoPublicKey = "••••1234",
            MercadoPagoWebhookSecret = "••••1234",
            MercadoPagoMode = "prod"
        });

        Assert.False(result.IsError);
        Assert.Equal("enc:existing-access-token", existing.MercadoPagoAccessTokenEncrypted);
        Assert.Equal("APP_USR-PUBLIC_KEY_ABCD1234", existing.MercadoPagoPublicKey);
        Assert.Equal("enc:existing-webhook-secret", existing.MercadoPagoWebhookSecretEncrypted);
        protector.Verify(p => p.EncryptAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Update_DisablingMercadoPago_KeepsCredentialsButFlipsEnabled()
    {
        var service = CreateService(out var repository, out _, out _, out var protector);
        var storeId = Guid.NewGuid();
        var existing = BuildConfiguredSettings(storeId);

        repository
            .Setup(r => r.GetByStoreIdAsync(storeId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(existing);

        var result = await service.UpdateAsync(storeId, new UpdateStoreSettingsRequest
        {
            RequireIndependentApprover = true,
            MercadoPagoEnabled = false
        });

        Assert.False(result.IsError);
        Assert.False(existing.MercadoPagoEnabled);
        Assert.False(result.Value.MercadoPagoEnabled);
        // Credentials remain persisted (enabled is the availability gate).
        Assert.Equal("enc:existing-access-token", existing.MercadoPagoAccessTokenEncrypted);
        protector.Verify(p => p.EncryptAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    // ── Timezone validation (spec display-sales-in-user-timezone) ──

    [Fact]
    public async Task Update_WithValidIanaTimezone_PersistsValue()
    {
        var service = CreateService(out var repository, out var unitOfWork, out _);
        var storeId = Guid.NewGuid();
        var existing = new StoreSettings(Guid.NewGuid(), storeId);

        repository
            .Setup(r => r.GetByStoreIdAsync(storeId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(existing);

        var result = await service.UpdateAsync(storeId, new UpdateStoreSettingsRequest
        {
            RequireIndependentApprover = true,
            Timezone = "America/Argentina/Buenos_Aires"
        });

        Assert.False(result.IsError);
        Assert.Equal("America/Argentina/Buenos_Aires", existing.Timezone);
        Assert.Equal("America/Argentina/Buenos_Aires", result.Value.Timezone);
        unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Update_WithUnknownTimezone_ReturnsValidation_AndLeavesStoredValueUnchanged()
    {
        var service = CreateService(out var repository, out var unitOfWork, out _);
        var storeId = Guid.NewGuid();
        var existing = new StoreSettings(Guid.NewGuid(), storeId);
        existing.UpdateTimezone("America/Argentina/Buenos_Aires");

        repository
            .Setup(r => r.GetByStoreIdAsync(storeId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(existing);

        var result = await service.UpdateAsync(storeId, new UpdateStoreSettingsRequest
        {
            RequireIndependentApprover = true,
            Timezone = "Not/AZone"
        });

        Assert.True(result.IsError);
        Assert.Equal(ErrorType.Validation, result.FirstError.Type);
        Assert.Equal("America/Argentina/Buenos_Aires", existing.Timezone);
        unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Update_WithWindowsTimezoneId_NormalizesToIana()
    {
        var service = CreateService(out var repository, out _, out _);
        var storeId = Guid.NewGuid();
        var existing = new StoreSettings(Guid.NewGuid(), storeId);

        repository
            .Setup(r => r.GetByStoreIdAsync(storeId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(existing);

        var result = await service.UpdateAsync(storeId, new UpdateStoreSettingsRequest
        {
            RequireIndependentApprover = true,
            Timezone = "Argentina Standard Time"
        });

        Assert.False(result.IsError);
        Assert.Equal("America/Argentina/Buenos_Aires", existing.Timezone);
        Assert.Equal("America/Argentina/Buenos_Aires", result.Value.Timezone);
    }

    [Fact]
    public async Task Update_WithEmptyTimezone_ClearsOverride()
    {
        var service = CreateService(out var repository, out _, out _);
        var storeId = Guid.NewGuid();
        var existing = new StoreSettings(Guid.NewGuid(), storeId);
        existing.UpdateTimezone("America/Argentina/Buenos_Aires");

        repository
            .Setup(r => r.GetByStoreIdAsync(storeId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(existing);

        var result = await service.UpdateAsync(storeId, new UpdateStoreSettingsRequest
        {
            RequireIndependentApprover = true,
            Timezone = "  "
        });

        Assert.False(result.IsError);
        Assert.Null(existing.Timezone);
        Assert.Null(result.Value.Timezone);
    }

    // ── Delivery capability toggle (spec store-commerce-capabilities-140) ──

    [Fact]
    public async Task GetAsync_WhenMissing_ReturnsNull_AndDoesNotWrite()
    {
        var service = CreateService(out var repository, out var unitOfWork, out _);
        var storeId = Guid.NewGuid();

        repository
            .Setup(r => r.GetByStoreIdAsync(storeId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((StoreSettings?)null);

        var dto = await service.GetAsync(storeId);

        Assert.Null(dto);
        repository.Verify(r => r.AddAsync(It.IsAny<StoreSettings>(), It.IsAny<CancellationToken>()), Times.Never);
        unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GetAsync_WhenExists_ReturnsReadOnlyDto()
    {
        var service = CreateService(out var repository, out var unitOfWork, out _);
        var storeId = Guid.NewGuid();
        var existing = new StoreSettings(Guid.NewGuid(), storeId);
        existing.UpdateDeliveryEnabled(false);

        repository
            .Setup(r => r.GetByStoreIdAsync(storeId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(existing);

        var dto = await service.GetAsync(storeId);

        Assert.NotNull(dto);
        Assert.Equal(storeId, dto.StoreId);
        Assert.False(dto.DeliveryEnabled);
        unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task NewSettings_DefaultToDeliveryEnabled()
    {
        var settings = new StoreSettings(Guid.NewGuid(), Guid.NewGuid());

        Assert.True(settings.DeliveryEnabled);
    }

    [Fact]
    public async Task Update_DeliveryDisabled_PersistsValue()
    {
        var service = CreateService(out var repository, out var unitOfWork, out _);
        var storeId = Guid.NewGuid();
        var existing = new StoreSettings(Guid.NewGuid(), storeId);

        repository
            .Setup(r => r.GetByStoreIdAsync(storeId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(existing);

        var result = await service.UpdateAsync(storeId, new UpdateStoreSettingsRequest
        {
            RequireIndependentApprover = true,
            DeliveryEnabled = false
        });

        Assert.False(result.IsError);
        Assert.False(existing.DeliveryEnabled);
        Assert.False(result.Value.DeliveryEnabled);
        unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Update_DeliveryReEnabled_PersistsValue()
    {
        var service = CreateService(out var repository, out _, out _);
        var storeId = Guid.NewGuid();
        var existing = new StoreSettings(Guid.NewGuid(), storeId);
        existing.UpdateDeliveryEnabled(false);

        repository
            .Setup(r => r.GetByStoreIdAsync(storeId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(existing);

        var result = await service.UpdateAsync(storeId, new UpdateStoreSettingsRequest
        {
            RequireIndependentApprover = true,
            DeliveryEnabled = true
        });

        Assert.False(result.IsError);
        Assert.True(existing.DeliveryEnabled);
        Assert.True(result.Value.DeliveryEnabled);
    }

    [Fact]
    public async Task Update_WithoutDeliveryField_KeepsStoredValue()
    {
        var service = CreateService(out var repository, out _, out _);
        var storeId = Guid.NewGuid();
        var existing = new StoreSettings(Guid.NewGuid(), storeId);
        existing.UpdateDeliveryEnabled(false);

        repository
            .Setup(r => r.GetByStoreIdAsync(storeId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(existing);

        var result = await service.UpdateAsync(storeId, new UpdateStoreSettingsRequest
        {
            RequireIndependentApprover = false,
            Timezone = "America/Argentina/Buenos_Aires"
        });

        Assert.False(result.IsError);
        Assert.False(existing.DeliveryEnabled);
        Assert.False(result.Value.DeliveryEnabled);
    }

    [Fact]
    public async Task Update_EnablingMercadoPagoWithoutLinkedAccount_ReturnsCodedValidationError_AndDoesNotSave()
    {
        var service = CreateService(out var repository, out var unitOfWork, out _, out _);
        var storeId = Guid.NewGuid();
        var existing = new StoreSettings(Guid.NewGuid(), storeId);

        repository
            .Setup(r => r.GetByStoreIdAsync(storeId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(existing);

        var result = await service.UpdateAsync(storeId, new UpdateStoreSettingsRequest
        {
            RequireIndependentApprover = true,
            MercadoPagoEnabled = true
        });

        Assert.True(result.IsError);
        Assert.Equal(ErrorType.Validation, result.FirstError.Type);
        Assert.Equal(StoreSettingsErrorCodes.MercadoPagoNotLinked, result.FirstError.Code);
        Assert.Equal(StoreSettingsErrorCodes.MercadoPagoNotLinkedMessage, result.FirstError.Description);
        Assert.NotEqual(true, existing.MercadoPagoEnabled);
        unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    // ── Card-payment switch: "mercadopago-not-linked" only on an off-to-on change ──

    private static (StoreSettingsService Service, Mock<IUnitOfWork> UnitOfWork, StoreSettings Settings) ArrangeMercadoPago(
        StoreSettings settings)
    {
        var service = CreateService(out var repository, out var unitOfWork, out _, out var protector);
        repository
            .Setup(r => r.GetByStoreIdAsync(settings.StoreId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(settings);
        protector
            .Setup(p => p.EncryptAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string v, CancellationToken _) => "enc:" + v);
        return (service, unitOfWork, settings);
    }

    private static StoreSettings BuildSettings(bool? enabled, string? accessTokenEncrypted, string? publicKey)
    {
        var settings = new StoreSettings(Guid.NewGuid(), Guid.NewGuid());
        settings.UpdateMercadoPagoCredentials(
            enabled, accessTokenEncrypted, publicKey,
            webhookSecretEncrypted: null, mode: null, collectorId: null, userId: null,
            refreshTokenEncrypted: null);
        return settings;
    }

    [Fact]
    public async Task Update_TurningCardOn_WithStoredCredentials_IsAllowed()
    {
        var (service, unitOfWork, settings) = ArrangeMercadoPago(
            BuildSettings(false, "enc:stored-token", "APP_USR-STORED-PK"));

        var result = await service.UpdateAsync(settings.StoreId, new UpdateStoreSettingsRequest
        {
            RequireIndependentApprover = true,
            MercadoPagoEnabled = true
        });

        Assert.False(result.IsError);
        Assert.True(settings.MercadoPagoEnabled);
        unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Update_TurningCardOn_WithCredentialsInSameRequest_IsAllowed()
    {
        var (service, _, settings) = ArrangeMercadoPago(BuildSettings(false, null, null));

        var result = await service.UpdateAsync(settings.StoreId, new UpdateStoreSettingsRequest
        {
            RequireIndependentApprover = true,
            MercadoPagoEnabled = true,
            MercadoPagoAccessToken = "APP_USR-new-token",
            MercadoPagoPublicKey = "APP_USR-new-pk"
        });

        Assert.False(result.IsError);
        Assert.True(settings.MercadoPagoEnabled);
        Assert.Equal("enc:APP_USR-new-token", settings.MercadoPagoAccessTokenEncrypted);
        Assert.Equal("APP_USR-new-pk", settings.MercadoPagoPublicKey);
    }

    [Fact]
    public async Task Update_TurningCardOn_WithMaskedPlaceholders_KeepsStoredCredentials_AndIsAllowed()
    {
        var (service, _, settings) = ArrangeMercadoPago(
            BuildSettings(false, "enc:stored-token", "APP_USR-STORED-PK1234"));

        var result = await service.UpdateAsync(settings.StoreId, new UpdateStoreSettingsRequest
        {
            RequireIndependentApprover = true,
            MercadoPagoEnabled = true,
            MercadoPagoAccessToken = "••••oken",
            MercadoPagoPublicKey = "••••1234"
        });

        Assert.False(result.IsError);
        Assert.True(settings.MercadoPagoEnabled);
        Assert.Equal("enc:stored-token", settings.MercadoPagoAccessTokenEncrypted);
        Assert.Equal("APP_USR-STORED-PK1234", settings.MercadoPagoPublicKey);
    }

    [Fact]
    public async Task Update_TurningCardOn_WithMaskedPlaceholdersButNothingStored_Returns400()
    {
        var (service, unitOfWork, settings) = ArrangeMercadoPago(BuildSettings(false, null, null));

        var result = await service.UpdateAsync(settings.StoreId, new UpdateStoreSettingsRequest
        {
            RequireIndependentApprover = true,
            MercadoPagoEnabled = true,
            MercadoPagoAccessToken = "••••",
            MercadoPagoPublicKey = "••••"
        });

        Assert.True(result.IsError);
        Assert.Equal(StoreSettingsErrorCodes.MercadoPagoNotLinked, result.FirstError.Code);
        Assert.NotEqual(true, settings.MercadoPagoEnabled);
        unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(null)]
    public async Task Update_SwitchOffOrOmitted_WithoutCredentials_IsAllowed(bool? requested)
    {
        var (service, unitOfWork, settings) = ArrangeMercadoPago(BuildSettings(false, null, null));

        var result = await service.UpdateAsync(settings.StoreId, new UpdateStoreSettingsRequest
        {
            RequireIndependentApprover = true,
            MercadoPagoEnabled = requested,
            Timezone = "America/Argentina/Buenos_Aires"
        });

        Assert.False(result.IsError);
        Assert.NotEqual(true, settings.MercadoPagoEnabled);
        unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Update_AlreadyOnStoreWithoutCredentials_CanSaveUnrelatedSettings()
    {
        // Legacy data / OAuth that returned no public key: switch stored on, no credentials.
        var (service, unitOfWork, settings) = ArrangeMercadoPago(BuildSettings(true, "enc:stored-token", null));

        var result = await service.UpdateAsync(settings.StoreId, new UpdateStoreSettingsRequest
        {
            RequireIndependentApprover = true,
            MercadoPagoEnabled = true, // the client always sends the current switch value
            Timezone = "America/Argentina/Buenos_Aires",
            DeliveryEnabled = true
        });

        Assert.False(result.IsError);
        Assert.True(settings.MercadoPagoEnabled);
        Assert.Equal("America/Argentina/Buenos_Aires", settings.Timezone);
        Assert.True(settings.DeliveryEnabled);
        unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Update_AlreadyOnStoreWithoutCredentials_CanTurnCardOff()
    {
        var (service, _, settings) = ArrangeMercadoPago(BuildSettings(true, null, null));

        var result = await service.UpdateAsync(settings.StoreId, new UpdateStoreSettingsRequest
        {
            RequireIndependentApprover = true,
            MercadoPagoEnabled = false
        });

        Assert.False(result.IsError);
        Assert.False(settings.MercadoPagoEnabled);
    }

    [Fact]
    public async Task Update_TurningCardOn_FromUnsetWithOnlyAccessToken_Returns400()
    {
        var (service, _, settings) = ArrangeMercadoPago(BuildSettings(null, "enc:stored-token", null));

        var result = await service.UpdateAsync(settings.StoreId, new UpdateStoreSettingsRequest
        {
            RequireIndependentApprover = true,
            MercadoPagoEnabled = true
        });

        Assert.True(result.IsError);
        Assert.Equal(StoreSettingsErrorCodes.MercadoPagoNotLinked, result.FirstError.Code);
    }
}
