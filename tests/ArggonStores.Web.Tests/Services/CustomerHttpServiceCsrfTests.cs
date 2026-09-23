using System.Net;
using System.Text.Json;
using ArggonStores.Shared.Account;
using ArggonStores.Web.Services;
using ArggonStores.Web.Tests.Common;

namespace ArggonStores.Web.Tests.Services;

/// <summary>
/// Customer HTTP pipeline rules pinned by bug-storefront-session-budgets-lockout:
/// safe methods never resolve an antiforgery token (they are not validated for it, and
/// resolving one burned the antiforgery budget on every read), and a mutation whose
/// token cannot be resolved is never sent — it fails with a retry hint instead of
/// reaching the API and surfacing as "invalid credentials".
/// </summary>
public class CustomerHttpServiceCsrfTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private sealed class StubHandler : HttpMessageHandler
    {
        public List<(HttpMethod Method, string Endpoint, string? CsrfHeader)> Requests { get; } = [];

        public Func<HttpResponseMessage> Respond { get; set; } =
            () => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("[]") };

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var csrf = request.Headers.TryGetValues("X-CSRF-TOKEN", out var values) ? values.FirstOrDefault() : null;
            Requests.Add((request.Method, request.RequestUri!.AbsolutePath.TrimStart('/'), csrf));
            return Task.FromResult(Respond());
        }
    }

    private static (AddressService Service, StubHandler Handler, FakeCustomerSession Session) CreateAddressService(string? csrfToken)
    {
        var handler = new StubHandler();
        var httpClient = new HttpClient(handler) { BaseAddress = new Uri("http://api.test/") };
        var session = new FakeCustomerSession("access-token", csrfToken);
        var service = new AddressService(httpClient, session, JsonOptions, Mock.Of<Microsoft.Extensions.Logging.ILogger<AddressService>>());
        return (service, handler, session);
    }

    [Fact]
    public async Task Read_DoesNotResolveAntiforgeryToken_AndSendsNoHeader()
    {
        var (service, handler, session) = CreateAddressService(csrfToken: "csrf");

        await service.GetAddressesAsync();

        Assert.Equal(0, session.CsrfCalls);
        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Null(request.CsrfHeader);
    }

    [Fact]
    public async Task Mutation_ResolvesAntiforgeryToken_AndSendsIt()
    {
        var (service, handler, session) = CreateAddressService(csrfToken: "csrf");
        handler.Respond = () => new HttpResponseMessage(HttpStatusCode.Created)
        {
            Content = new StringContent(
                JsonSerializer.Serialize(new CustomerAddressDto { Id = Guid.NewGuid(), Label = "Casa", Line1 = "Av 1", City = "Lima", StateOrProvince = "Lima" }, JsonOptions),
                System.Text.Encoding.UTF8,
                "application/json")
        };

        await service.CreateAsync(new CustomerAddressRequest { Label = "Casa", Line1 = "Av 1", City = "Lima", StateOrProvince = "Lima" });

        Assert.Equal(1, session.CsrfCalls);
        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("csrf", request.CsrfHeader);
    }

    [Fact]
    public async Task Mutation_WhenCsrfUnavailable_ThrowsRetryHint_AndSendsNothing()
    {
        var (service, handler, session) = CreateAddressService(csrfToken: null);

        var ex = await Assert.ThrowsAsync<CustomerCsrfUnavailableException>(() =>
            service.CreateAsync(new CustomerAddressRequest { Label = "Casa", Line1 = "Av 1", City = "Lima", StateOrProvince = "Lima" }));

        Assert.Equal(CustomerHttpService.CsrfUnavailableMessage, ex.Message);
        Assert.Equal(1, session.CsrfCalls);
        Assert.Empty(handler.Requests); // never sent without the header
    }
}
