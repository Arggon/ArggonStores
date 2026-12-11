using ArggonStores.Domain.ValueObjects;
using ArggonStores.Application.Auth;
using ArggonStores.Application.Privacy;
using ArggonStores.Application.Billing;
using ArggonStores.Application.Legal;
using ArggonStores.Application.Stores;
using ArggonStores.Domain.Configuration;
using Microsoft.Extensions.Options;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Tenancy;
using ArggonStores.Domain.Enums;
using ArggonStores.Shared.Store;
using ErrorOr;
using Moq;

namespace ArggonStores.Tests.Services;

public class StoreServiceUnitTests
{
    private static Mock<IRefreshTokenRepository> _lastRefreshTokens = null!;
    private static Mock<IStoreActivityChecker> _lastActivityChecker = null!;

    private static StoreService CreateService(
        out Mock<IStoreRepository> storeRepository,
        out Mock<IUserRepository> userRepository,
        out Mock<IStoreSettingsRepository> settingsRepository,
        out Mock<IUnitOfWork> unitOfWork,
        out Mock<IPasswordHasher> passwordHasher,
        bool published = true,
        IInternationalTransferConsentService? dataTransferConsent = null,
        IDataTransferConsentRepository? dataTransferConsents = null)
    {
        storeRepository = new Mock<IStoreRepository>();
        userRepository = new Mock<IUserRepository>();
        settingsRepository = new Mock<IStoreSettingsRepository>();
        unitOfWork = new Mock<IUnitOfWork>();
        passwordHasher = new Mock<IPasswordHasher>();

        passwordHasher.Setup(h => h.Hash(It.IsAny<string>())).Returns("hashed-password");

        var docs = new Mock<IMerchantAgreementDocumentRepository>();
        docs.Setup(d => d.GetAsync(It.IsAny<MerchantAgreementDocumentType>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((MerchantAgreementDocumentType type, string ver, string loc, CancellationToken _) =>
                MerchantAgreementDocument.Create(type, ver, loc, type.ToString() + "-body\n", DateTime.UtcNow));
        var acceptance = new MerchantAgreementAcceptanceService(
            new Mock<IMerchantAgreementAcceptanceRepository>().Object,
            docs.Object,
            unitOfWork.Object,
            Options.Create(new MerchantAgreementOptions { Published = published }));

        var tenant = new Mock<ITenantContext>();
        tenant.Setup(t => t.RunAs(It.IsAny<Guid>(), It.IsAny<string>()))
            .Returns(Mock.Of<IDisposable>());
        return new StoreService(
            storeRepository.Object,
            userRepository.Object,
            settingsRepository.Object,
            unitOfWork.Object,
            passwordHasher.Object,
            (_lastRefreshTokens = new Mock<IRefreshTokenRepository>()).Object,
            (_lastActivityChecker = new Mock<IStoreActivityChecker>()).Object,
            new Mock<ITrialSubscriptionOnRegister>().Object,
            acceptance,
            tenant.Object,
            dataTransferConsent ?? TestDataTransferConsent.Disabled,
            dataTransferConsents ?? new RecordingDataTransferConsentRepository());
    }

    private static CreateStoreDto BuildRequest(string? subdomain = "mystore", string? username = "owner", string? password = "secret123")
    {
        return new CreateStoreDto
        {
            Name = "My Store",
            Address = "123 Main St",
            Phone = "555-123-4567",
            Email = "owner@example.com",
            Cuit = "20-12345678-6",
            Subdomain = subdomain!,
            OwnerUsername = username,
            OwnerPassword = password,
            AcceptTerms = true,
            AcceptDpa = true,
        };
    }


    [Fact]
    public void MerchantAgreementOptions_Published_DefaultsOff()
    {
        Assert.False(new MerchantAgreementOptions().Published);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Register_AsksTheAcceptanceServiceForTheGate(bool published)
    {
        var acceptance = new Mock<IMerchantAgreementAcceptanceService>();
        acceptance.SetupGet(a => a.IsPublished).Returns(published);
        var storeRepository = new Mock<IStoreRepository>();
        var service = new StoreService(
            storeRepository.Object,
            new Mock<IUserRepository>().Object,
            new Mock<IStoreSettingsRepository>().Object,
            new Mock<IUnitOfWork>().Object,
            new Mock<IPasswordHasher>().Object,
            new Mock<IRefreshTokenRepository>().Object,
            new Mock<IStoreActivityChecker>().Object,
            new Mock<ITrialSubscriptionOnRegister>().Object,
            acceptance.Object,
            new Mock<ITenantContext>().Object,
            TestDataTransferConsent.Disabled,
            new RecordingDataTransferConsentRepository());
        var request = BuildRequest();
        request.Name = string.Empty;

        var result = await service.RegisterAsync(request);

        acceptance.VerifyGet(a => a.IsPublished, Times.Once);
        Assert.True(result.IsError);
        Assert.Equal(
            published ? "Store.Name" : MerchantAgreementErrorCodes.SelfSignupClosed,
            result.FirstError.Code);
        if (!published)
        {
            Assert.Equal(
                MerchantAgreementErrorCodes.SelfSignupClosedDetailEn,
                result.FirstError.Metadata![MerchantAgreementErrorCodes.DetailEnKey]);
        }
    }

    [Fact]
    public async Task Register_SelfSignupGateOff_WithTheDataTransferConsentOn_RefusesWithTheGate_BeforeTheConsent()
    {
        var consents = new Mock<IDataTransferConsentRepository>(MockBehavior.Strict);
        var service = CreateService(
            out var storeRepository, out var userRepository, out _, out _, out _,
            published: false,
            dataTransferConsent: TestDataTransferConsent.Enabled(),
            dataTransferConsents: consents.Object);

        var result = await service.RegisterAsync(BuildRequest());

        Assert.True(result.IsError);
        Assert.Equal(ErrorType.Validation, result.FirstError.Type);
        Assert.Equal(MerchantAgreementErrorCodes.SelfSignupClosed, result.FirstError.Code);
        Assert.Equal(
            MerchantAgreementErrorCodes.SelfSignupClosedDetailEn,
            result.FirstError.Metadata![MerchantAgreementErrorCodes.DetailEnKey]);
        storeRepository.Verify(r => r.GetBySubdomainAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        userRepository.Verify(r => r.GetByUsernameAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        storeRepository.Verify(r => r.AddAsync(It.IsAny<Store>(), It.IsAny<CancellationToken>()), Times.Never);
        consents.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public async Task Register_SelfSignupGateOff_RefusesBeforeAnyLookupOrWrite(bool terms, bool dpa)
    {
        var service = CreateService(
            out var storeRepository, out var userRepository, out var settingsRepository, out var unitOfWork, out _,
            published: false);
        var request = BuildRequest();
        request.AcceptTerms = terms;
        request.AcceptDpa = dpa;

        var result = await service.RegisterAsync(request);

        Assert.True(result.IsError);
        Assert.Equal(ErrorType.Validation, result.FirstError.Type);
        Assert.Equal(MerchantAgreementErrorCodes.SelfSignupClosed, result.FirstError.Code);
        Assert.NotNull(result.FirstError.Metadata);
        Assert.Contains("cerrada por ahora", result.FirstError.Description);
        Assert.DoesNotContain("borrador", result.FirstError.Description);
        storeRepository.Verify(r => r.GetBySubdomainAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        userRepository.Verify(r => r.GetByUsernameAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        storeRepository.Verify(r => r.AddAsync(It.IsAny<Store>(), It.IsAny<CancellationToken>()), Times.Never);
        userRepository.Verify(r => r.AddAsync(It.IsAny<User>(), It.IsAny<CancellationToken>()), Times.Never);
        settingsRepository.Verify(r => r.AddAsync(It.IsAny<StoreSettings>(), It.IsAny<CancellationToken>()), Times.Never);
        unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }


    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task Register_MissingAgreementAcceptance_ReturnsValidationError(bool terms, bool dpa)
    {
        var service = CreateService(out var storeRepository, out _, out _, out _, out _);
        var request = BuildRequest();
        request.AcceptTerms = terms;
        request.AcceptDpa = dpa;

        var result = await service.RegisterAsync(request);

        Assert.True(result.IsError);
        Assert.Equal("MerchantAgreement.AcceptanceRequired", result.FirstError.Code);
        storeRepository.Verify(r => r.AddAsync(It.IsAny<Store>(), It.IsAny<CancellationToken>()), Times.Never);
    }


    [Fact]
    public async Task Register_MissingName_ReturnsValidationError()
    {
        var service = CreateService(out _, out _, out _, out _, out _);

        var request = BuildRequest();
        request.Name = "";

        var result = await service.RegisterAsync(request);

        Assert.True(result.IsError);
        Assert.Equal(ErrorType.Validation, result.FirstError.Type);
        Assert.Equal("Store.Name", result.FirstError.Code);
        Assert.Equal("Store name is required.", result.FirstError.Description);
    }

    [Fact]
    public async Task Register_MissingAddress_ReturnsValidationError()
    {
        var service = CreateService(out _, out _, out _, out _, out _);

        var request = BuildRequest();
        request.Address = "   ";

        var result = await service.RegisterAsync(request);

        Assert.True(result.IsError);
        Assert.Equal(ErrorType.Validation, result.FirstError.Type);
        Assert.Equal("Store.Address", result.FirstError.Code);
        Assert.Equal("Store address is required.", result.FirstError.Description);
    }

    [Fact]
    public async Task Register_MissingSubdomain_ReturnsValidationError()
    {
        var service = CreateService(out _, out _, out _, out _, out _);

        var request = BuildRequest(subdomain: null);

        var result = await service.RegisterAsync(request);

        Assert.True(result.IsError);
        Assert.Equal(ErrorType.Validation, result.FirstError.Type);
        Assert.Equal("Store.Subdomain", result.FirstError.Code);
        Assert.Equal("Store subdomain is required.", result.FirstError.Description);
    }

    [Theory]
    [InlineData("under_score", "El subdominio solo puede tener letras minúsculas, números y guiones, sin empezar ni terminar con guion ni tener dos guiones seguidos.")]
    [InlineData("has space", "El subdominio solo puede tener letras minúsculas, números y guiones, sin empezar ni terminar con guion ni tener dos guiones seguidos.")]
    [InlineData("-leading", "El subdominio solo puede tener letras minúsculas, números y guiones, sin empezar ni terminar con guion ni tener dos guiones seguidos.")]
    [InlineData("trailing-", "El subdominio solo puede tener letras minúsculas, números y guiones, sin empezar ni terminar con guion ni tener dos guiones seguidos.")]
    [InlineData("abcdefghijklmnopqrstuvwxyz0123456789abcdefghijklmnopqrstuvwxyz0123456789a", "El subdominio puede tener hasta 63 caracteres. Probá con un nombre más corto.")]
    public async Task Register_InvalidSubdomain_ReturnsValidationError(string subdomain, string expected)
    {
        var service = CreateService(out _, out _, out _, out _, out _);

        var request = BuildRequest(subdomain: subdomain);

        var result = await service.RegisterAsync(request);

        Assert.True(result.IsError);
        Assert.Equal(ErrorType.Validation, result.FirstError.Type);
        Assert.Equal("Store.Subdomain", result.FirstError.Code);
        Assert.Equal(expected, result.FirstError.Description);
    }

    [Fact]
    public async Task Register_InvalidEmail_ReturnsValidationError()
    {
        var service = CreateService(out _, out _, out _, out _, out _);

        var request = BuildRequest();
        request.Email = "invalid-email";

        var result = await service.RegisterAsync(request);

        Assert.True(result.IsError);
        Assert.Equal(ErrorType.Validation, result.FirstError.Type);
        Assert.Equal("Store.Email", result.FirstError.Code);
        Assert.Equal("Store email is invalid.", result.FirstError.Description);
    }

    [Fact]
    public async Task Register_InvalidPhone_ReturnsValidationError()
    {
        var service = CreateService(out _, out _, out _, out _, out _);

        var request = BuildRequest();
        request.Phone = "abc123";

        var result = await service.RegisterAsync(request);

        Assert.True(result.IsError);
        Assert.Equal(ErrorType.Validation, result.FirstError.Type);
        Assert.Equal("Store.Phone", result.FirstError.Code);
        Assert.Equal("Store phone is invalid.", result.FirstError.Description);
    }

    [Fact]
    public async Task Register_MissingSellerData_ListsEveryMissingField()
    {
        var service = CreateService(out var storeRepository, out _, out _, out _, out _);

        var request = BuildRequest();
        request.Email = null;
        request.Cuit = "";

        var result = await service.RegisterAsync(request);

        Assert.True(result.IsError);
        Assert.Equal(ErrorType.Validation, result.FirstError.Type);
        Assert.Equal("Store.SellerData", result.FirstError.Code);
        Assert.Contains("CUIT", result.FirstError.Description, StringComparison.Ordinal);
        Assert.Contains("Correo de contacto", result.FirstError.Description, StringComparison.Ordinal);
        Assert.Contains("Res. SC 270/2020", result.FirstError.Description, StringComparison.Ordinal);
        storeRepository.Verify(r => r.GetBySubdomainAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        storeRepository.Verify(r => r.AddAsync(It.IsAny<Store>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData("20123456787")]
    [InlineData("20-12345678-7")]
    [InlineData("2012345678")]
    public async Task Register_InvalidCuit_ReturnsValidationError(string cuit)
    {
        var service = CreateService(out _, out _, out _, out _, out _);

        var request = BuildRequest();
        request.Cuit = cuit;

        var result = await service.RegisterAsync(request);

        Assert.True(result.IsError);
        Assert.Equal(ErrorType.Validation, result.FirstError.Type);
        Assert.Equal("Store.Cuit", result.FirstError.Code);
        Assert.Equal("El CUIT debe tener 11 dígitos y un dígito verificador válido.", result.FirstError.Description);
    }

    [Theory]
    [InlineData(null, "secret123", "Store.OwnerUsername", "Owner username is required.")]
    [InlineData("owner", null, "Store.OwnerPassword", "Owner password is required.")]
    public async Task Register_MissingOwnerCredentials_ReturnsValidationError(string? username, string? password, string code, string description)
    {
        var service = CreateService(out _, out _, out _, out _, out _);

        var request = BuildRequest(username: username, password: password);

        var result = await service.RegisterAsync(request);

        Assert.True(result.IsError);
        Assert.Equal(ErrorType.Validation, result.FirstError.Type);
        Assert.Equal(code, result.FirstError.Code);
        Assert.Equal(description, result.FirstError.Description);
    }

    [Fact]
    public async Task Register_DuplicateSubdomain_ReturnsValidationErrorWithCuratedCopy()
    {
        var service = CreateService(out var storeRepository, out _, out _, out _, out _);

        storeRepository
            .Setup(r => r.GetBySubdomainAsync("mystore", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Store(Guid.NewGuid(), "Existing", "1 St", null, null, null, null, null, null, "mystore", DateTime.UtcNow));

        var result = await service.RegisterAsync(BuildRequest());

        Assert.True(result.IsError);
        Assert.Equal(ErrorType.Validation, result.FirstError.Type);
        Assert.Equal("Store.Subdomain", result.FirstError.Code);
        Assert.Equal("A store with this subdomain already exists.", result.FirstError.Description);
    }

    [Fact]
    public async Task Register_DuplicateUsername_ReturnsValidationErrorWithCuratedCopy()
    {
        var service = CreateService(out _, out var userRepository, out _, out _, out _);

        userRepository
            .Setup(r => r.GetByUsernameAsync("owner", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new User { Id = Guid.NewGuid(), Username = "owner" });

        var result = await service.RegisterAsync(BuildRequest());

        Assert.True(result.IsError);
        Assert.Equal(ErrorType.Validation, result.FirstError.Type);
        Assert.Equal("Store.OwnerUsername", result.FirstError.Code);
        Assert.Equal("A user with this username already exists.", result.FirstError.Description);
    }


    [Fact]
    public async Task Register_Success_NormalizesSubdomainAndCreatesStoreAndOwner()
    {
        var service = CreateService(out var storeRepository, out var userRepository, out _, out var unitOfWork, out var passwordHasher);

        var request = BuildRequest(subdomain: "  My-Store  ");

        Store? addedStore = null;
        storeRepository
            .Setup(r => r.AddAsync(It.IsAny<Store>(), It.IsAny<CancellationToken>()))
            .Callback<Store, CancellationToken>((s, _) => addedStore = s)
            .Returns(Task.CompletedTask);

        var result = await service.RegisterAsync(request);

        Assert.False(result.IsError);
        var response = result.Value;
        Assert.NotEqual(Guid.Empty, response.StoreId);
        Assert.NotEqual(Guid.Empty, response.UserId);
        Assert.NotNull(addedStore);
        Assert.Equal("my-store", addedStore.Subdomain);
        Assert.Equal(response.StoreId, addedStore.Id);
        Assert.Equal("20123456786", addedStore.Cuit);

        userRepository.Verify(r => r.AddAsync(It.Is<User>(u =>
            u.Username == "owner" &&
            u.Role == UserRole.Manager &&
            u.StoreId == response.StoreId &&
            u.PasswordHash == "hashed-password" &&
            u.IsActive), It.IsAny<CancellationToken>()), Times.Once);
        passwordHasher.Verify(h => h.Hash("secret123"), Times.Once);
        unitOfWork.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }



    [Theory]
    [InlineData("ab", "El subdominio tiene que tener al menos 3 caracteres. Probá con un nombre más largo.")]
    [InlineData("a", "El subdominio tiene que tener al menos 3 caracteres. Probá con un nombre más largo.")]
    [InlineData("a--b", "El subdominio solo puede tener letras minúsculas, números y guiones, sin empezar ni terminar con guion ni tener dos guiones seguidos.")]
    public async Task Register_TooShortOrDoubleHyphenSubdomain_ReturnsVoseoMessage(string subdomain, string expected)
    {
        var service = CreateService(out _, out _, out _, out _, out _);

        var result = await service.RegisterAsync(BuildRequest(subdomain: subdomain));

        Assert.True(result.IsError);
        Assert.Equal("Store.Subdomain", result.FirstError.Code);
        Assert.Equal(expected, result.FirstError.Description);
    }

    [Theory]
    [InlineData("admin")]
    [InlineData("ADMIN")]
    [InlineData(" Www ")]
    public async Task Register_ReservedSubdomain_ReturnsReservedError(string subdomain)
    {
        var service = CreateService(out var storeRepository, out _, out _, out _, out _);

        var result = await service.RegisterAsync(BuildRequest(subdomain: subdomain));

        Assert.True(result.IsError);
        Assert.Equal(ErrorType.Validation, result.FirstError.Type);
        Assert.Equal("Store.Subdomain", result.FirstError.Code);
        Assert.Equal(StoreSubdomain.ReservedMessage, result.FirstError.Description);
        storeRepository.Verify(r => r.AddAsync(It.IsAny<Store>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData("a")]
    [InlineData("A")]
    public async Task Update_GrandfatheredSubdomainUnchanged_StillSaves(string requested)
    {
        var service = CreateService(out var storeRepository, out _, out _, out _, out _);
        var store = new Store(Guid.NewGuid(), "Legacy", "1 St", null, null, null, null, null, null, "a", DateTime.UtcNow);
        storeRepository.Setup(r => r.GetByIdAsync(store.Id, It.IsAny<CancellationToken>())).ReturnsAsync(store);
        storeRepository.Setup(r => r.GetBySubdomainAsync("a", It.IsAny<CancellationToken>())).ReturnsAsync(store);

        var result = await service.UpdateAsync(store.Id, new UpdateStoreDto { Name = "Legacy Renamed", Subdomain = requested });

        Assert.False(result.IsError);
        Assert.Equal("a", result.Value.Subdomain);
        Assert.Equal("Legacy Renamed", result.Value.Name);
    }

    [Theory]
    [InlineData("Dashboard", "Ese subdominio está reservado. Elegí otro.")]
    [InlineData("ab", "El subdominio tiene que tener al menos 3 caracteres. Probá con un nombre más largo.")]
    public async Task Update_ChangedSubdomain_MustFollowRule(string requested, string message)
    {
        var service = CreateService(out var storeRepository, out _, out _, out _, out _);
        var store = new Store(Guid.NewGuid(), "My Store", "1 St", null, null, null, null, null, null, "mystore", DateTime.UtcNow);
        storeRepository.Setup(r => r.GetByIdAsync(store.Id, It.IsAny<CancellationToken>())).ReturnsAsync(store);

        var result = await service.UpdateAsync(store.Id, new UpdateStoreDto { Subdomain = requested });

        Assert.True(result.IsError);
        Assert.Equal("Store.Subdomain", result.FirstError.Code);
        Assert.Equal(message, result.FirstError.Description);
        Assert.Equal("mystore", store.Subdomain);
    }

    [Fact]
    public async Task Update_ChangedValidSubdomain_IsNormalized()
    {
        var service = CreateService(out var storeRepository, out _, out _, out _, out _);
        var store = new Store(Guid.NewGuid(), "My Store", "1 St", null, null, null, null, null, null, "mystore", DateTime.UtcNow);
        storeRepository.Setup(r => r.GetByIdAsync(store.Id, It.IsAny<CancellationToken>())).ReturnsAsync(store);

        var result = await service.UpdateAsync(store.Id, new UpdateStoreDto { Subdomain = " New-Store " });

        Assert.False(result.IsError);
        Assert.Equal("new-store", result.Value.Subdomain);
    }


    [Fact]
    public async Task Update_WithFooterMessage_ReturnsDtoWithFooterMessage()
    {
        var service = CreateService(out var storeRepository, out _, out _, out _, out _);

        var store = new Store(Guid.NewGuid(), "My Store", "123 Main St", null, null, null, null, null, null, "mystore", DateTime.UtcNow);
        storeRepository
            .Setup(r => r.GetByIdAsync(store.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(store);

        var result = await service.UpdateAsync(store.Id, new UpdateStoreDto { FooterMessage = "Gracias por su compra" });

        Assert.False(result.IsError);
        Assert.Equal("Gracias por su compra", result.Value.FooterMessage);
    }

    [Fact]
    public async Task Update_WithoutFooterMessage_KeepsExistingFooterMessage()
    {
        var service = CreateService(out var storeRepository, out _, out _, out _, out _);

        var store = new Store(Guid.NewGuid(), "My Store", "123 Main St", null, null, null, null, null, null, "mystore", DateTime.UtcNow);
        SetFooterMessage(store, "Gracias por su compra");
        storeRepository
            .Setup(r => r.GetByIdAsync(store.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(store);

        var result = await service.UpdateAsync(store.Id, new UpdateStoreDto { Name = "Renamed Store" });

        Assert.False(result.IsError);
        Assert.Equal("Renamed Store", result.Value.Name);
        Assert.Equal("Gracias por su compra", result.Value.FooterMessage);
    }

    [Fact]
    public async Task Update_WithEmptyAddress_Succeeds_AndKeepsExistingAddress()
    {
        var service = CreateService(out var storeRepository, out _, out _, out _, out _);

        var store = new Store(Guid.NewGuid(), "My Store", string.Empty, null, null, null, null, null, null, "mystore", DateTime.UtcNow);
        storeRepository
            .Setup(r => r.GetByIdAsync(store.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(store);

        var result = await service.UpdateAsync(store.Id, new UpdateStoreDto { Name = "Renamed Store" });

        Assert.False(result.IsError);
        Assert.Equal("Renamed Store", result.Value.Name);
        Assert.Equal(string.Empty, result.Value.Address);
    }

    [Fact]
    public async Task Update_WithFooterMessageOver500Chars_ReturnsValidationError()
    {
        var service = CreateService(out var storeRepository, out _, out _, out _, out _);

        var store = new Store(Guid.NewGuid(), "My Store", "123 Main St", null, null, null, null, null, null, "mystore", DateTime.UtcNow);
        storeRepository
            .Setup(r => r.GetByIdAsync(store.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(store);

        var result = await service.UpdateAsync(store.Id, new UpdateStoreDto { FooterMessage = new string('x', 501) });

        Assert.True(result.IsError);
        Assert.Equal(ErrorType.Validation, result.FirstError.Type);
        Assert.Equal("Store.FooterMessage", result.FirstError.Code);
        Assert.Equal("Store footer message must be at most 500 characters long.", result.FirstError.Description);
    }

    [Fact]
    public async Task Update_MissingStore_ReturnsNotFoundError()
    {
        var service = CreateService(out var storeRepository, out _, out _, out _, out _);

        storeRepository
            .Setup(r => r.GetByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Store?)null);

        var result = await service.UpdateAsync(Guid.NewGuid(), new UpdateStoreDto { Name = "Renamed" });

        Assert.True(result.IsError);
        Assert.Equal(ErrorType.NotFound, result.FirstError.Type);
        Assert.Equal("Store.NotFound", result.FirstError.Code);
    }

    [Fact]
    public async Task GetBySubdomain_InactiveStore_ReturnsNull()
    {
        var service = CreateService(out var storeRepository, out _, out _, out _, out _);

        var store = new Store(Guid.NewGuid(), "My Store", "123 Main St", null, null, null, null, null, null, "mystore", DateTime.UtcNow);
        store.Deactivate();
        storeRepository
            .Setup(r => r.GetBySubdomainAsync("mystore", It.IsAny<CancellationToken>()))
            .ReturnsAsync(store);

        var result = await service.GetBySubdomainAsync("mystore");

        Assert.Null(result);
    }

    [Fact]
    public async Task GetBySubdomain_ActiveStore_ReturnsDto()
    {
        var service = CreateService(out var storeRepository, out _, out _, out _, out _);

        var store = new Store(Guid.NewGuid(), "My Store", "123 Main St", null, null, null, null, null, null, "mystore", DateTime.UtcNow);
        storeRepository
            .Setup(r => r.GetBySubdomainAsync("mystore", It.IsAny<CancellationToken>()))
            .ReturnsAsync(store);

        var result = await service.GetBySubdomainAsync("mystore");

        Assert.NotNull(result);
        Assert.Equal(store.Id, result.Id);
        Assert.Equal("My Store", result.Name);
        Assert.True(result.IsActive);
    }

    [Fact]
    public async Task GetById_Missing_ReturnsNull()
    {
        var service = CreateService(out var storeRepository, out _, out _, out _, out _);

        storeRepository
            .Setup(r => r.GetByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Store?)null);

        Assert.Null(await service.GetByIdAsync(Guid.NewGuid()));
    }

    [Fact]
    public async Task Delete_Missing_ReturnsFalse()
    {
        var service = CreateService(out var storeRepository, out _, out _, out _, out _);

        storeRepository
            .Setup(r => r.GetByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Store?)null);

        Assert.False(await service.DeleteAsync(Guid.NewGuid()));
    }

    [Fact]
    public async Task Delete_Existing_DeactivatesStoreAndSaves()
    {
        var service = CreateService(out var storeRepository, out _, out _, out var unitOfWork, out _);

        var store = new Store(Guid.NewGuid(), "My Store", "123 Main St", null, null, null, null, null, null, "mystore", DateTime.UtcNow);
        storeRepository
            .Setup(r => r.GetByIdAsync(store.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(store);

        var result = await service.DeleteAsync(store.Id);

        Assert.True(result);
        Assert.False(store.IsActive);
        storeRepository.Verify(r => r.Update(store), Times.Once);
        unitOfWork.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        _lastRefreshTokens.Verify(r => r.RevokeAllForStoreUsersAsync(store.Id, It.IsAny<CancellationToken>()), Times.Once);
        _lastActivityChecker.Verify(c => c.Invalidate(store.Id), Times.Once);
    }

    [Fact]
    public async Task GetActiveStores_ReturnsOnlyActiveStoresSortedByName()
    {
        var service = CreateService(out var storeRepository, out _, out _, out _, out _);

        var inactive = new Store(Guid.NewGuid(), "Zulu", "1 St", null, null, null, null, null, null, "zulu", DateTime.UtcNow);
        inactive.Deactivate();
        var activeB = new Store(Guid.NewGuid(), "Bravo", "2 St", null, null, null, null, null, null, "bravo", DateTime.UtcNow);
        var activeA = new Store(Guid.NewGuid(), "Alpha", "3 St", null, null, null, null, null, null, "alpha", DateTime.UtcNow);

        storeRepository
            .Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([inactive, activeB, activeA]);

        var result = await service.GetActiveStoresAsync();

        Assert.Equal(2, result.Count);
        Assert.Equal(["Alpha", "Bravo"], result.Select(s => s.Name));
    }


    [Fact]
    public async Task GetSummaryById_PopulatesFooterMessage()
    {
        var service = CreateService(out var storeRepository, out _, out _, out _, out _);

        var store = new Store(Guid.NewGuid(), "My Store", "123 Main St", null, null, null, null, null, null, "mystore", DateTime.UtcNow);
        SetFooterMessage(store, "Gracias por su compra");
        storeRepository
            .Setup(r => r.GetByIdAsync(store.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(store);

        var summary = await service.GetSummaryByIdAsync(store.Id);

        Assert.NotNull(summary);
        Assert.Equal("Gracias por su compra", summary.FooterMessage);
    }

    [Fact]
    public async Task GetActiveStores_PopulatesFooterMessage()
    {
        var service = CreateService(out var storeRepository, out _, out _, out _, out _);

        var store = new Store(Guid.NewGuid(), "My Store", "123 Main St", null, null, null, null, null, null, "mystore", DateTime.UtcNow);
        SetFooterMessage(store, "Gracias por su compra");
        storeRepository
            .Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([store]);

        var result = await service.GetActiveStoresAsync();

        var summary = Assert.Single(result);
        Assert.Equal("Gracias por su compra", summary.FooterMessage);
    }

    private static void SetFooterMessage(Store store, string? footerMessage)
    {
        typeof(Store).GetProperty(nameof(Store.FooterMessage))!
            .SetValue(store, footerMessage);
    }
}
