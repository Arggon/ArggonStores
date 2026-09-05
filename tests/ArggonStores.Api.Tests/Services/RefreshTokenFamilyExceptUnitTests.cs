using ArggonStores.Application.Auth;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Configuration;
using ArggonStores.Infrastructure.Auth;
using Moq;

namespace ArggonStores.Tests.Services;

/// <summary>
/// Unit tests for <see cref="RefreshTokenService.RevokeAllForCustomerExceptFamilyAsync"/>
/// (openspec add-customer-checkout-profile — change-password revocation): with a cookie
/// session only the raw keep token's family survives; without one (non-cookie client)
/// the fallback is a full sign-out, matching the password-reset behaviour.
/// </summary>
public class RefreshTokenFamilyExceptUnitTests
{
    private static RefreshTokenService CreateService(
        Mock<IRefreshTokenRepository> repository,
        Mock<IUnitOfWork> unitOfWork)
    {
        return new RefreshTokenService(
            repository.Object,
            unitOfWork.Object,
            new JwtSettings { RefreshTokenExpiryDays = 7 });
    }

    [Fact]
    public async Task WithKeepToken_DelegatesToFamilyScopedRepositoryCall()
    {
        var repository = new Mock<IRefreshTokenRepository>();
        var unitOfWork = new Mock<IUnitOfWork>();
        var service = CreateService(repository, unitOfWork);
        var customerId = Guid.NewGuid();

        await service.RevokeAllForCustomerExceptFamilyAsync(customerId, "raw-keep-token");

        repository.Verify(
            r => r.RevokeAllForCustomerExceptFamilyAsync(customerId, It.IsAny<string>(), It.IsAny<CancellationToken>()),
            Times.Once);
        // The raw token must never reach the repository — only its hash.
        repository.Verify(
            r => r.RevokeAllForCustomerExceptFamilyAsync(customerId, "raw-keep-token", It.IsAny<CancellationToken>()),
            Times.Never);
        repository.Verify(r => r.RevokeAllForCustomerAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
        unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task NoKeepToken_FallsBackToFullCustomerRevoke()
    {
        var repository = new Mock<IRefreshTokenRepository>();
        var unitOfWork = new Mock<IUnitOfWork>();
        var service = CreateService(repository, unitOfWork);
        var customerId = Guid.NewGuid();

        await service.RevokeAllForCustomerExceptFamilyAsync(customerId, rawKeepToken: "");

        repository.Verify(r => r.RevokeAllForCustomerAsync(customerId, It.IsAny<CancellationToken>()), Times.Once);
        repository.Verify(
            r => r.RevokeAllForCustomerExceptFamilyAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<CancellationToken>()),
            Times.Never);
        unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task NullKeepToken_FallsBackToFullCustomerRevoke()
    {
        var repository = new Mock<IRefreshTokenRepository>();
        var unitOfWork = new Mock<IUnitOfWork>();
        var service = CreateService(repository, unitOfWork);
        var customerId = Guid.NewGuid();

        await service.RevokeAllForCustomerExceptFamilyAsync(customerId, rawKeepToken: "");

        repository.Verify(r => r.RevokeAllForCustomerAsync(customerId, It.IsAny<CancellationToken>()), Times.Once);
        repository.Verify(
            r => r.RevokeAllForCustomerExceptFamilyAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }
}
