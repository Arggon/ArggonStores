using ArggonStores.Application.Auth;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Configuration;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Auth;
using Moq;

namespace ArggonStores.Tests.Services;

/// <summary>
/// Unit tests for subject typing in <see cref="RefreshTokenService"/> (task 2.4):
/// staff tokens carry UserId + SubjectType.Staff, customer tokens carry
/// CustomerId + SubjectType.Customer, rotation propagates the subject, reuse
/// detection revokes the whole family scoped to the subject, and customer
/// families can be revoked independently of staff families.
/// </summary>
public class RefreshTokenSubjectTypeUnitTests
{
    private const string RawToken = "raw-token-value";

    private static string HashOf(string raw) =>
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(raw)));

    private static RefreshTokenService CreateService(
        Mock<IRefreshTokenRepository> repository,
        Mock<IUnitOfWork> unitOfWork)
    {
        return new RefreshTokenService(
            repository.Object,
            unitOfWork.Object,
            new JwtSettings { RefreshTokenExpiryDays = 7 });
    }

    private static void SetupToken(Mock<IRefreshTokenRepository> repository, RefreshToken token)
    {
        repository
            .Setup(r => r.GetByHashAsync(HashOf(RawToken), It.IsAny<CancellationToken>()))
            .ReturnsAsync(token);
    }

    [Fact]
    public async Task issue_staff_token_sets_user_id_and_staff_subject()
    {
        var repository = new Mock<IRefreshTokenRepository>();
        var unitOfWork = new Mock<IUnitOfWork>();
        var service = CreateService(repository, unitOfWork);
        var userId = Guid.NewGuid();

        var issued = await service.IssueRefreshTokenAsync(userId, null);

        Assert.Equal(userId, issued.Token.UserId);
        Assert.Null(issued.Token.CustomerId);
        Assert.Equal(RefreshTokenSubjectType.Staff, issued.Token.SubjectType);
    }

    [Fact]
    public async Task issue_customer_token_sets_customer_id_and_customer_subject()
    {
        var repository = new Mock<IRefreshTokenRepository>();
        var unitOfWork = new Mock<IUnitOfWork>();
        var service = CreateService(repository, unitOfWork);
        var customerId = Guid.NewGuid();

        var issued = await service.IssueCustomerRefreshTokenAsync(customerId, null);

        Assert.Equal(customerId, issued.Token.CustomerId);
        Assert.Null(issued.Token.UserId);
        Assert.Equal(RefreshTokenSubjectType.Customer, issued.Token.SubjectType);
    }

    [Fact]
    public async Task rotation_propagates_customer_subject_to_rotated_token()
    {
        var repository = new Mock<IRefreshTokenRepository>();
        var unitOfWork = new Mock<IUnitOfWork>();
        var service = CreateService(repository, unitOfWork);
        var customerId = Guid.NewGuid();

        var parent = new RefreshToken
        {
            Id = Guid.NewGuid(),
            CustomerId = customerId,
            SubjectType = RefreshTokenSubjectType.Customer,
            TokenHash = HashOf(RawToken),
            ExpiresAt = DateTime.UtcNow.AddDays(7),
            CreatedAt = DateTime.UtcNow.AddMinutes(-5)
        };
        SetupToken(repository, parent);

        var issued = await service.ValidateAndRotateAsync(RawToken, null);

        Assert.NotNull(issued);
        Assert.Equal(RefreshTokenSubjectType.Customer, issued!.Token.SubjectType);
        Assert.Equal(customerId, issued.Token.CustomerId);
        Assert.Null(issued.Token.UserId);
        Assert.Equal(issued.Token.TokenHash, parent.ReplacedByTokenHash);
        Assert.NotNull(parent.RevokedAt);
    }

    [Fact]
    public async Task rotation_propagates_staff_subject_to_rotated_token()
    {
        var repository = new Mock<IRefreshTokenRepository>();
        var unitOfWork = new Mock<IUnitOfWork>();
        var service = CreateService(repository, unitOfWork);
        var userId = Guid.NewGuid();

        var parent = new RefreshToken
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            SubjectType = RefreshTokenSubjectType.Staff,
            TokenHash = HashOf(RawToken),
            ExpiresAt = DateTime.UtcNow.AddDays(7),
            CreatedAt = DateTime.UtcNow.AddMinutes(-5)
        };
        SetupToken(repository, parent);

        var issued = await service.ValidateAndRotateAsync(RawToken, null);

        Assert.NotNull(issued);
        Assert.Equal(RefreshTokenSubjectType.Staff, issued!.Token.SubjectType);
        Assert.Equal(userId, issued.Token.UserId);
        Assert.Null(issued.Token.CustomerId);
    }

    [Fact]
    public async Task customer_reuse_detection_revokes_only_the_customer_family()
    {
        var repository = new Mock<IRefreshTokenRepository>();
        var unitOfWork = new Mock<IUnitOfWork>();
        var service = CreateService(repository, unitOfWork);
        var customerId = Guid.NewGuid();

        var parent = new RefreshToken
        {
            Id = Guid.NewGuid(),
            CustomerId = customerId,
            SubjectType = RefreshTokenSubjectType.Customer,
            TokenHash = HashOf(RawToken),
            ExpiresAt = DateTime.UtcNow.AddDays(7),
            CreatedAt = DateTime.UtcNow.AddMinutes(-5),
            RevokedAt = DateTime.UtcNow.AddMinutes(-1),
            ReplacedByTokenHash = "child-hash"
        };
        SetupToken(repository, parent);

        var issued = await service.ValidateAndRotateAsync(RawToken, null);

        Assert.Null(issued);
        repository.Verify(r => r.RevokeAllForCustomerAsync(customerId, It.IsAny<CancellationToken>()), Times.Once);
        repository.Verify(r => r.RevokeAllForUserAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
        unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task staff_reuse_detection_revokes_only_the_staff_family()
    {
        var repository = new Mock<IRefreshTokenRepository>();
        var unitOfWork = new Mock<IUnitOfWork>();
        var service = CreateService(repository, unitOfWork);
        var userId = Guid.NewGuid();

        var parent = new RefreshToken
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            SubjectType = RefreshTokenSubjectType.Staff,
            TokenHash = HashOf(RawToken),
            ExpiresAt = DateTime.UtcNow.AddDays(7),
            CreatedAt = DateTime.UtcNow.AddMinutes(-5),
            RevokedAt = DateTime.UtcNow.AddMinutes(-1),
            ReplacedByTokenHash = "child-hash"
        };
        SetupToken(repository, parent);

        var issued = await service.ValidateAndRotateAsync(RawToken, null);

        Assert.Null(issued);
        repository.Verify(r => r.RevokeAllForUserAsync(userId, It.IsAny<CancellationToken>()), Times.Once);
        repository.Verify(r => r.RevokeAllForCustomerAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task revoke_family_for_customer_token_revokes_customer_family_only()
    {
        var repository = new Mock<IRefreshTokenRepository>();
        var unitOfWork = new Mock<IUnitOfWork>();
        var service = CreateService(repository, unitOfWork);
        var customerId = Guid.NewGuid();

        var token = new RefreshToken
        {
            Id = Guid.NewGuid(),
            CustomerId = customerId,
            SubjectType = RefreshTokenSubjectType.Customer,
            TokenHash = HashOf(RawToken),
            ExpiresAt = DateTime.UtcNow.AddDays(7),
            CreatedAt = DateTime.UtcNow.AddMinutes(-5)
        };
        SetupToken(repository, token);

        await service.RevokeFamilyAsync(RawToken);

        repository.Verify(r => r.RevokeAllForCustomerAsync(customerId, It.IsAny<CancellationToken>()), Times.Once);
        repository.Verify(r => r.RevokeAllForUserAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task revoke_family_for_unknown_token_is_a_no_op()
    {
        var repository = new Mock<IRefreshTokenRepository>();
        var unitOfWork = new Mock<IUnitOfWork>();
        var service = CreateService(repository, unitOfWork);

        repository
            .Setup(r => r.GetByHashAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((RefreshToken?)null);

        await service.RevokeFamilyAsync(RawToken);

        repository.Verify(r => r.RevokeAllForCustomerAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
        repository.Verify(r => r.RevokeAllForUserAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }
}
