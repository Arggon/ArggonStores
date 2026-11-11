using ArggonStores.Domain.ValueObjects;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArggonStores.Application.Stores;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Exceptions;
using ArggonStores.Shared.Store;
using ArggonStores.Tests.Common;
using ErrorOr;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Tests.Controllers;

/// <summary>
/// Security regression tests (task-api-endurecer-register-con-errores-tipados):
/// the anonymous store-registration endpoint must never echo internal exception
/// messages. Known validation failures surface only the service's curated client-safe
/// copy as typed result errors; any unexpected exception is contained by the global
/// exception handler's generic 500 body. Regression for the former
/// `catch (DomainValidationException) return BadRequest(ex.Message)` pattern, where a
/// future throw with internal detail would have leaked to anonymous clients.
/// </summary>
public class StoresRegisterErrorSanitizationTests
    : IClassFixture<PostgreSqlDatabaseFixture<StoresRegisterErrorSanitizationTests>>
{
    private readonly PostgreSqlDatabaseFixture<StoresRegisterErrorSanitizationTests> _fixture;

    private const string InternalDetail = "INTERNAL-STORE-DETAIL-do-not-leak";
    private const string SeededSubdomain = "register-sanitize";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public StoresRegisterErrorSanitizationTests(
        PostgreSqlDatabaseFixture<StoresRegisterErrorSanitizationTests> fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task Register_WhenServiceThrowsUnexpectedly_ReturnsGeneric500WithoutInternalDetail()
    {
        await using var factory = await CreateFactoryWithThrowingServiceAsync();
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/stores/register", ValidRequest("throwing-svc"), JsonOptions);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains("Internal Server Error", body);
        Assert.DoesNotContain(InternalDetail, body);
        Assert.DoesNotContain("DomainValidation", body);
    }

    [Fact]
    public async Task Register_WhenDuplicateSubdomain_KeepsCurated400Message()
    {
        await _fixture.ResetDatabaseAsync();
        await using (var context = _fixture.CreateContext())
        {
            await context.Stores.AddAsync(new Store(
                Guid.NewGuid(), "Existing Store", "1 Existing St",
                null, null, null, null, null, null, SeededSubdomain, DateTime.UtcNow));
            await context.SaveChangesAsync();
        }

        using var factory = new IntegrationTestFactory(_fixture.ConnectionString, IntegrationTestFactory.AgreementPublishedConfig);
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/stores/register", ValidRequest(SeededSubdomain), JsonOptions);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Equal("A store with this subdomain already exists.", body);
    }

    [Fact]
    public async Task Register_WhenSubdomainInvalid_KeepsCurated400Message()
    {
        await _fixture.ResetDatabaseAsync();

        using var factory = new IntegrationTestFactory(_fixture.ConnectionString, IntegrationTestFactory.AgreementPublishedConfig);
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/stores/register", ValidRequest("under_score"), JsonOptions);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Equal("El subdominio solo puede tener letras minúsculas, números y guiones, sin empezar ni terminar con guion ni tener dos guiones seguidos.", body);
    }

    [Theory]
    [InlineData("Admin")]
    [InlineData("  WWW  ")]
    public async Task Register_WhenSubdomainReserved_Returns400WithReservedMessage(string subdomain)
    {
        await _fixture.ResetDatabaseAsync();

        using var factory = new IntegrationTestFactory(_fixture.ConnectionString, IntegrationTestFactory.AgreementPublishedConfig);
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/stores/register", ValidRequest(subdomain), JsonOptions);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("Ese subdominio está reservado. Elegí otro.", await response.Content.ReadAsStringAsync());
    }

    private static CreateStoreDto ValidRequest(string subdomain) => new()
    {
        Name = "Sanitize Test Store",
        Address = "Test St 123",
        Subdomain = subdomain,
        OwnerUsername = $"owner_{subdomain.Replace("-", "_")}",
        OwnerPassword = "SanitizePass123!",
        AcceptTerms = true,
        AcceptDpa = true,
    };

    /// <summary>
    /// Replaces IStoreService with a stub whose RegisterAsync throws with an
    /// internal-looking message, simulating a future uncurated throw behind the
    /// anonymous endpoint.
    /// </summary>
    private async Task<WebApplicationFactory<Program>> CreateFactoryWithThrowingServiceAsync()
    {
        await _fixture.ResetDatabaseAsync();

        return new IntegrationTestFactory(_fixture.ConnectionString, IntegrationTestFactory.AgreementPublishedConfig)
            .WithWebHostBuilder(builder =>
            {
                builder.ConfigureServices(services =>
                {
                    services.AddScoped<IStoreService>(_ => new ThrowingStoreService());
                });
            });
    }

    private sealed class ThrowingStoreService : IStoreService
    {
        public Task<StoreSummaryDto?> GetSummaryByIdAsync(Guid id, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public Task<List<StoreSummaryDto>> GetActiveStoresAsync(CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public Task<StoreDto?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public Task<StoreDto?> GetBySubdomainAsync(string subdomain, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public Task<ErrorOr<RegisterStoreResponseDto>> RegisterAsync(CreateStoreDto request, string? clientIpAddress = null, string? clientUserAgent = null, CancellationToken cancellationToken = default)
            => throw new DomainValidationException(InternalDetail);

        public Task<ErrorOr<StoreDto>> UpdateAsync(Guid id, UpdateStoreDto request, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();
    }
}
