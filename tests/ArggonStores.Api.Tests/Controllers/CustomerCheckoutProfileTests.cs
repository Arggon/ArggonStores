using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using ArggonStores.Domain.Configuration;
using ArggonStores.Application.Payments;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Shared.Account;
using ArggonStores.Shared.Auth;
using ArggonStores.Shared.Payment;
using ArggonStores.Shared.Products;
using ArggonStores.Tests.Common;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

namespace ArggonStores.Tests.Controllers;

/// <summary>
/// Integration tests for the customer checkout/profile API surface (openspec change
/// add-customer-checkout-profile, group 1): saved-address CRUD + one-default invariant,
/// the customer-scoped cross-store order history and CustomerId stamping on checkout
/// order creation (guest path unchanged).
/// </summary>
public class CustomerCheckoutProfileTests : IClassFixture<PostgreSqlDatabaseFixture<CustomerCheckoutProfileTests>>, IAsyncLifetime
{
    private const string AntiforgeryHeader = "X-CSRF-TOKEN";
    private const string StrongPassword = "Passw0rd1!";
    private const string StaffUsername = "checkout-tests-staff";
    private const string StaffPassword = "StaffPass123!";

    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    private static readonly Guid StoreId = Guid.Parse("c0000000-0000-0000-0000-000000000001");
    private static readonly Guid OtherStoreId = Guid.Parse("c0000000-0000-0000-0000-000000000002");
    private const string StoreSubdomain = "checkout-store";
    private const string OtherStoreSubdomain = "other-checkout-store";
    private static readonly Guid ProductMilkId = Guid.Parse("c0000000-0000-0000-0000-000000000003");
    private static readonly Guid CategoryId = Guid.Parse("c0000000-0000-0000-0000-000000000004");

    private readonly PostgreSqlDatabaseFixture<CustomerCheckoutProfileTests> _fixture;
    private readonly WebApplicationFactory<Program> _factory;
    private HttpClient _client = null!;

    public CustomerCheckoutProfileTests(PostgreSqlDatabaseFixture<CustomerCheckoutProfileTests> fixture)
    {
        _fixture = fixture;
        // Antiforgery cookies are Always-secure in every real environment; tests over
        // plain HTTP override the policy (same test-side-only override as the
        // AccountControllerTests factory).
        _factory = CreateFactory();
    }

    private WebApplicationFactory<Program> CreateFactory()
    {
        // Antiforgery cookies are Always-secure in every real environment; tests over
        // plain HTTP override the policy (same test-side-only override as the
        // AccountControllerTests factory).
        return new IntegrationTestFactory(_fixture.ConnectionString)
            .WithWebHostBuilder(builder =>
            {
                builder.ConfigureAppConfiguration((_, config) =>
                {
                    config.AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["Antiforgery:CookieSecurePolicy"] = "SameAsRequest"
                    });
                });
            });
    }

    public async Task InitializeAsync()
    {
        _client = _factory.CreateClient();

        await _fixture.ResetDatabaseAsync();
        await using var context = _fixture.CreateContext();

        if (!await context.Users.AnyAsync(u => u.Username == StaffUsername))
        {
            context.Users.Add(new User
            {
                Id = Guid.NewGuid(),
                Username = StaffUsername,
                PasswordHash = BCrypt.Net.BCrypt.HashPassword(StaffPassword),
                FullName = "Staff Subject",
                Role = UserRole.Cashier,
                IsActive = true,
                CreatedAt = DateTime.UtcNow
            });
            await context.SaveChangesAsync();
        }
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    // ── 1.1 address CRUD + one-default invariant ──

    [Fact]
    public async Task AddressCrud_CreateUpdateListDelete_Succeeds()
    {
        var auth = await RegisterAsync($"addr_{Guid.NewGuid():N}@test.com");

        // create
        var create = new HttpRequestMessage(HttpMethod.Post, "/api/account/addresses")
        {
            Content = JsonContent.Create(new CustomerAddressRequest
            {
                Label = "Home",
                Line1 = "Calle Falsa 123",
                City = "Springfield",
                StateOrProvince = "BSAS"
            })
        };
        Authorize(create, auth.AccessToken);
        var createResponse = await SendWithFreshAntiforgeryTokenAsync(create, auth.AccessToken);
        var createBody = await createResponse.Content.ReadAsStringAsync();
        Assert.True(createResponse.StatusCode == HttpStatusCode.Created, $"POST addresses → {createResponse.StatusCode}: {createBody}");
        var created = await createResponse.Content.ReadFromJsonAsync<CustomerAddressDto>(JsonOptions);
        Assert.NotNull(created);
        Assert.True(created.IsDefault); // first address always becomes default

        // update
        var update = new HttpRequestMessage(HttpMethod.Put, $"/api/account/addresses/{created.Id}")
        {
            Content = JsonContent.Create(new CustomerAddressRequest
            {
                Label = "Home (edited)",
                Line1 = "Calle Verdadera 456",
                Line2 = "Piso 2",
                City = "Springfield",
                StateOrProvince = "BSAS",
                PostalCode = "1234"
            })
        };
        Authorize(update, auth.AccessToken);
        var updateResponse = await SendWithFreshAntiforgeryTokenAsync(update, auth.AccessToken);
        var updateBody = await updateResponse.Content.ReadAsStringAsync();
        Assert.True(updateResponse.StatusCode == HttpStatusCode.OK, $"PUT addresses → {updateResponse.StatusCode}: {updateBody}");
        var updated = await updateResponse.Content.ReadFromJsonAsync<CustomerAddressDto>(JsonOptions);
        Assert.Equal("Home (edited)", updated!.Label);
        Assert.Equal("Piso 2", updated.Line2);
        Assert.Equal("1234", updated.PostalCode);

        // list
        var listResponse = await SendAuthorizedAsync(HttpMethod.Get, "/api/account/addresses", auth.AccessToken);
        listResponse.EnsureSuccessStatusCode();
        var list = await listResponse.Content.ReadFromJsonAsync<List<CustomerAddressDto>>(JsonOptions);
        Assert.Single(list!);
        Assert.Equal(created.Id, list![0].Id);

        // delete
        var delete = new HttpRequestMessage(HttpMethod.Delete, $"/api/account/addresses/{created.Id}");
        Authorize(delete, auth.AccessToken);
        Assert.Equal(HttpStatusCode.OK, (await SendWithFreshAntiforgeryTokenAsync(delete, auth.AccessToken)).StatusCode);

        var listAfterDelete = await SendAuthorizedAsync(HttpMethod.Get, "/api/account/addresses", auth.AccessToken);
        var empty = await listAfterDelete.Content.ReadFromJsonAsync<List<CustomerAddressDto>>(JsonOptions);
        Assert.Empty(empty!);

        // deleting an unknown address is a 404
        var deleteUnknown = new HttpRequestMessage(HttpMethod.Delete, $"/api/account/addresses/{Guid.NewGuid()}");
        Authorize(deleteUnknown, auth.AccessToken);
        Assert.Equal(HttpStatusCode.NotFound, (await SendWithFreshAntiforgeryTokenAsync(deleteUnknown, auth.AccessToken)).StatusCode);
    }

    [Fact]
    public async Task SetDefault_ClearsPreviousDefault()
    {
        var auth = await RegisterAsync($"default_{Guid.NewGuid():N}@test.com");

        var first = await CreateAddressAsync(auth.AccessToken, "First", "Line 1", isDefault: true);
        var second = await CreateAddressAsync(auth.AccessToken, "Second", "Line 2", isDefault: true);

        // creating the second as default must have cleared the first
        var list = await ListAddressesAsync(auth.AccessToken);
        Assert.Equal(2, list.Count);
        Assert.False(list.Single(a => a.Id == first.Id).IsDefault);
        Assert.True(list.Single(a => a.Id == second.Id).IsDefault);

        // the explicit set-default endpoint moves the default back to the first
        var setDefault = new HttpRequestMessage(HttpMethod.Put, $"/api/account/addresses/{first.Id}/default");
        Authorize(setDefault, auth.AccessToken);
        var response = await SendWithFreshAntiforgeryTokenAsync(setDefault, auth.AccessToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var after = await ListAddressesAsync(auth.AccessToken);
        Assert.True(after.Single(a => a.Id == first.Id).IsDefault);
        Assert.False(after.Single(a => a.Id == second.Id).IsDefault);

        // set-default with an unknown address is a 404, never corrupts the invariant
        var unknown = new HttpRequestMessage(HttpMethod.Put, $"/api/account/addresses/{Guid.NewGuid()}/default");
        Authorize(unknown, auth.AccessToken);
        Assert.Equal(HttpStatusCode.NotFound, (await SendWithFreshAntiforgeryTokenAsync(unknown, auth.AccessToken)).StatusCode);
        var stillOne = await ListAddressesAsync(auth.AccessToken);
        Assert.Single(stillOne, a => a.IsDefault);
    }

    [Fact]
    public async Task AddressEndpoints_RequireCustomerSession()
    {
        // anonymous → 401
        Assert.Equal(HttpStatusCode.Unauthorized, (await _client.GetAsync("/api/account/addresses")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _client.GetAsync("/api/account/orders")).StatusCode);

        var auth = await RegisterAsync($"noauth_{Guid.NewGuid():N}@test.com");

        // no antiforgery token on a mutation → 400
        var noAf = new HttpRequestMessage(HttpMethod.Post, "/api/account/addresses")
        {
            Content = JsonContent.Create(new CustomerAddressRequest { Label = "X", Line1 = "Y", City = "Z", StateOrProvince = "W" })
        };
        noAf.Headers.Authorization = new("Bearer", auth.AccessToken);
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.SendAsync(noAf)).StatusCode);

        // a staff token must NOT satisfy the Customer policy → 403
        var staffToken = await LoginStaffAsync();
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAuthorizedAsync(HttpMethod.Get, "/api/account/addresses", staffToken)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAuthorizedAsync(HttpMethod.Get, "/api/account/orders", staffToken)).StatusCode);
    }

    // ── 1.2 customer-scoped, paginated order history ──

    [Fact]
    public async Task Orders_ReturnsOnlySessionCustomerOrders_WithStoreIdentity()
    {
        var email = $"orders_{Guid.NewGuid():N}@test.com";
        var now = DateTime.UtcNow;

        // Two orders explicitly linked to the session customer across stores, plus one
        // stranger order that must never leak. (Guest auto-claim at register is disabled
        // per #1045 — linking is done explicitly here.)
        Guid storeOrderId;
        Guid customerAndStoreOrderId;
        await using (var context = _fixture.CreateContext())
        {
            await SeedStoresAsync(context);
            var stranger = new EcommerceOrder(Guid.NewGuid(), StoreId, Guid.NewGuid(), null!, "Stranger", "stranger@test.com", null,
                FulfillmentMethod.Pickup, null, null, null, null, null, null, 3m, 0.3m, 3.3m, now);
            await context.EcommerceOrders.AddAsync(stranger);
            await context.SaveChangesAsync();
        }

        var auth = await RegisterAsync(email);

        await using (var context = _fixture.CreateContext())
        {
            var customerId = await context.Customers.AsNoTracking()
                .Where(c => c.Email == email)
                .Select(c => c.Id)
                .SingleAsync();
            var storeOrder = new EcommerceOrder(Guid.NewGuid(), StoreId, Guid.NewGuid(), null!, "Guest Snapshot", email, null,
                FulfillmentMethod.Delivery, "Line1", null, "City", "State", null, null, 1m, 0.1m, 1.1m, now);
            storeOrder.SetCustomer(customerId);
            var otherStoreOrder = new EcommerceOrder(Guid.NewGuid(), OtherStoreId, Guid.NewGuid(), null!, "Guest Snapshot 2", email, null,
                FulfillmentMethod.Pickup, null, null, null, null, null, null, 2m, 0.2m, 2.2m, now.AddMinutes(-1));
            otherStoreOrder.SetCustomer(customerId);
            await context.EcommerceOrders.AddRangeAsync(storeOrder, otherStoreOrder);
            await context.SaveChangesAsync();
            storeOrderId = storeOrder.Id;
            customerAndStoreOrderId = otherStoreOrder.Id;
        }

        var response = await SendAuthorizedAsync(HttpMethod.Get, "/api/account/orders", auth.AccessToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var page = await response.Content.ReadFromJsonAsync<PaginatedResponse<CustomerOrderDto>>(JsonOptions);
        Assert.NotNull(page);
        Assert.Equal(2, page.TotalCount);
        Assert.Equal(2, page.Items.Count);

        // store identity is present and correct per row (cross-store grouping, spec
        // customer-profile-pages); the stranger's order is not included.
        var storeRows = page.Items.Where(o => o.StoreSubdomain == StoreSubdomain).ToList();
        var otherRows = page.Items.Where(o => o.StoreSubdomain == OtherStoreSubdomain).ToList();
        Assert.Single(storeRows);
        Assert.Single(otherRows);
        Assert.Equal("Checkout Store", storeRows[0].StoreName);
        Assert.Equal("Other Checkout Store", otherRows[0].StoreName);
        // the stranger's order (total 3.30) is never included
        Assert.All(page.Items, o => Assert.NotEqual(3.3m, o.Total));
        Assert.Contains(storeOrderId, page.Items.Select(o => o.Id));
        Assert.Contains(customerAndStoreOrderId, page.Items.Select(o => o.Id));
    }

    [Fact]
    public async Task Register_DoesNotClaimMatchingUnclaimedGuestOrder()
    {
        // #1045 hotfix: email match alone must not attach a guest order at register.
        var email = $"noclaim_{Guid.NewGuid():N}@test.com";
        var now = DateTime.UtcNow;
        Guid guestOrderId;

        await using (var context = _fixture.CreateContext())
        {
            await SeedStoresAsync(context);
            var guest = new EcommerceOrder(Guid.NewGuid(), StoreId, Guid.NewGuid(), null!, "Guest Snapshot", email, null,
                FulfillmentMethod.Delivery, "Line1", null, "City", "State", null, null, 1m, 0.1m, 1.1m, now);
            await context.EcommerceOrders.AddAsync(guest);
            await context.SaveChangesAsync();
            guestOrderId = guest.Id;
        }

        var auth = await RegisterAsync(email);
        Assert.False(string.IsNullOrEmpty(auth.AccessToken));

        await using (var context = _fixture.CreateContext())
        {
            var order = await context.EcommerceOrders.AsNoTracking()
                .SingleAsync(o => o.Id == guestOrderId);
            Assert.Null(order.CustomerId);
            Assert.Equal(email, order.CustomerEmail);
        }
    }

    [Fact]
    public async Task Orders_Pagination_Works()
    {
        var email = $"paging_{Guid.NewGuid():N}@test.com";
        var customer = new Customer(Guid.NewGuid(), email, BCrypt.Net.BCrypt.HashPassword(StrongPassword), "Paging Customer");
        var now = DateTime.UtcNow;

        await using (var context = _fixture.CreateContext())
        {
            await SeedStoresAsync(context);
            await context.Customers.AddAsync(customer);
            for (var i = 0; i < 3; i++)
            {
                var order = new EcommerceOrder(Guid.NewGuid(), StoreId, Guid.NewGuid(), null!, "Paging Customer", email, null,
                    FulfillmentMethod.Pickup, null, null, null, null, null, null, 1m, 0.1m, 1.1m, now.AddMinutes(-i));
                order.SetCustomer(customer.Id);
                await context.EcommerceOrders.AddAsync(order);
            }

            await context.SaveChangesAsync();
        }

        var auth = await LoginAsync(email);

        var page1Response = await SendAuthorizedAsync(HttpMethod.Get, "/api/account/orders?page=1&pageSize=2", auth.AccessToken);
        var page1 = await page1Response.Content.ReadFromJsonAsync<PaginatedResponse<CustomerOrderDto>>(JsonOptions);
        Assert.NotNull(page1);
        Assert.Equal(1, page1.Page);
        Assert.Equal(2, page1.PageSize);
        Assert.Equal(3, page1.TotalCount);
        Assert.Equal(2, page1.TotalPages);
        Assert.Equal(2, page1.Items.Count);

        var page2Response = await SendAuthorizedAsync(HttpMethod.Get, "/api/account/orders?page=2&pageSize=2", auth.AccessToken);
        var page2 = await page2Response.Content.ReadFromJsonAsync<PaginatedResponse<CustomerOrderDto>>(JsonOptions);
        Assert.NotNull(page2);
        Assert.Single(page2.Items);
        Assert.NotEqual(page1.Items[0].Id, page2.Items[0].Id);
        Assert.All(page1.Items, o => Assert.Equal(StoreSubdomain, o.StoreSubdomain));
    }

    // ── 1.3 checkout stamps CustomerId; guest path unchanged ──

    [Fact]
    public async Task Checkout_WithCustomerToken_StampsCustomerId_WithRequestSnapshot()
    {
        var auth = await RegisterAsync($"checkout_{Guid.NewGuid():N}@test.com");
        await using (var context = _fixture.CreateContext())
        {
            await SeedCheckoutCatalogAsync(context);
        }

        var cartId = await CreateCartAsync();

        var orderRequest = new HttpRequestMessage(HttpMethod.Post, $"/api/storefront/orders?subdomain={StoreSubdomain}")
        {
            Content = JsonContent.Create(new CreateOrderRequest
            {
                CartId = cartId,
                CustomerName = "Snapshot Name",
                CustomerEmail = "snapshot@test.com",
                CustomerPhone = "+5491100000001",
                FulfillmentMethod = "Delivery",
                ShippingAddressLine1 = "Saved Line 1",
                City = "Saved City",
                StateOrProvince = "Saved State"
            })
        };
        orderRequest.Headers.Authorization = new("Bearer", auth.AccessToken);
        var response = await _client.SendAsync(orderRequest);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        // CustomerId comes from the session (not from the request body), while the
        // customer data snapshot comes from the (possibly edited) request values.
        await using var verification = _fixture.CreateContext();
        var order = await verification.EcommerceOrders.AsNoTracking()
            .SingleAsync(o => o.CustomerName == "Snapshot Name");
        Assert.Equal(auth.Customer.Id, order.CustomerId);
        Assert.Equal("snapshot@test.com", order.CustomerEmail);
        Assert.Equal("Saved Line 1", order.ShippingAddressLine1);
    }

    /// <summary>
    /// bug-storefront-signed-in-orders-saved-as-guest: a checkout submitted with the customer
    /// bearer must persist CustomerId and show up in the account order history. The client-side
    /// omission (the storefront POST went out without the bearer) is what left the history empty.
    /// </summary>
    [Fact]
    public async Task Checkout_WithCustomerToken_AppearsInAccountOrders()
    {
        var auth = await RegisterAsync($"checkout_orders_{Guid.NewGuid():N}@test.com");
        await using (var context = _fixture.CreateContext())
        {
            await SeedCheckoutCatalogAsync(context);
        }

        var cartId = await CreateCartAsync();

        var orderRequest = new HttpRequestMessage(HttpMethod.Post, $"/api/storefront/orders?subdomain={StoreSubdomain}")
        {
            Content = JsonContent.Create(new CreateOrderRequest
            {
                CartId = cartId,
                CustomerName = "Signed-in Shopper",
                CustomerEmail = "signed-in@test.com",
                FulfillmentMethod = "Pickup"
            })
        };
        orderRequest.Headers.Authorization = new("Bearer", auth.AccessToken);
        var response = await _client.SendAsync(orderRequest);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var created = await response.Content.ReadFromJsonAsync<AnonymousOrderResponseDto>(JsonOptions);
        Assert.NotNull(created);

        // The persisted order is linked to the session customer...
        await using (var verification = _fixture.CreateContext())
        {
            var order = await verification.EcommerceOrders.AsNoTracking()
                .SingleAsync(o => o.Id == created!.Id);
            Assert.Equal(auth.Customer.Id, order.CustomerId);
        }

        // ...and therefore listed in the account order history — the user-visible symptom
        // was "Todavía no tienes pedidos." on /account/orders after a signed-in checkout.
        var ordersResponse = await SendAuthorizedAsync(HttpMethod.Get, "/api/account/orders", auth.AccessToken);
        Assert.Equal(HttpStatusCode.OK, ordersResponse.StatusCode);
        var page = await ordersResponse.Content.ReadFromJsonAsync<PaginatedResponse<CustomerOrderDto>>(JsonOptions);
        Assert.NotNull(page);
        var row = Assert.Single(page.Items, o => o.Id == created!.Id);
        Assert.Equal(StoreSubdomain, row.StoreSubdomain);
        Assert.Equal(1, page.TotalCount);
    }

    [Fact]
    public async Task GuestCheckout_LeavesCustomerIdNull()
    {
        await using (var context = _fixture.CreateContext())
        {
            await SeedCheckoutCatalogAsync(context);
        }

        var cartId = await CreateCartAsync();

        var response = await _client.PostAsJsonAsync(
            $"/api/storefront/orders?subdomain={StoreSubdomain}",
            new CreateOrderRequest
            {
                CartId = cartId,
                CustomerName = "Guest Name",
                CustomerEmail = "guest@test.com",
                FulfillmentMethod = "Pickup"
            });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        await using var verification = _fixture.CreateContext();
        var order = await verification.EcommerceOrders.AsNoTracking()
            .SingleAsync(o => o.CustomerEmail == "guest@test.com");
        Assert.Null(order.CustomerId);
    }

    // ── failed-bearer hardening (task-storefront-bearer-stamp-reject, PR #583 follow-up) ──

    // POST /api/storefront/orders is [AllowAnonymous] with optional customer stamping, so
    // a presented bearer that FAILS authentication (expired/invalid) would read as guest
    // and silently create a guest order while the client believes it is signed in —
    // bug-storefront-signed-in-orders-saved-as-guest's server-side twin. The endpoint must
    // reject such requests with 401. The legitimate paths stay pinned above: a valid
    // customer bearer stamps (Checkout_WithCustomerToken_*) and no Authorization header is
    // the unchanged guest checkout (GuestCheckout_LeavesCustomerIdNull).

    [Fact]
    public async Task Checkout_WithInvalidBearer_IsRejectedUnauthorized_NotSilentlyGuest()
    {
        await using (var context = _fixture.CreateContext())
        {
            await SeedCheckoutCatalogAsync(context);
        }

        var cartId = await CreateCartAsync();
        var email = $"invalid-bearer_{Guid.NewGuid():N}@test.com";

        var request = new HttpRequestMessage(HttpMethod.Post, $"/api/storefront/orders?subdomain={StoreSubdomain}")
        {
            Content = JsonContent.Create(new CreateOrderRequest
            {
                CartId = cartId,
                CustomerName = "Invalid Bearer Shopper",
                CustomerEmail = email,
                FulfillmentMethod = "Pickup"
            })
        };
        // Not parseable as a JWT: the bearer handler fails authentication and leaves the
        // endpoint's User unauthenticated (the default for any presented-but-failed
        // bearer: expired, tampered, unparseable).
        request.Headers.Authorization = new("Bearer", "not-a-jwt");

        var response = await _client.SendAsync(request);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);

        // No order of any kind was created for this checkout — in particular not a
        // silently-stamped guest one.
        await using var verification = _fixture.CreateContext();
        Assert.Empty(await verification.EcommerceOrders.AsNoTracking()
            .Where(o => o.CustomerEmail == email)
            .ToListAsync());
    }

    [Fact]
    public async Task Checkout_WithExpiredBearer_IsRejectedUnauthorized_NotSilentlyGuest()
    {
        await using (var context = _fixture.CreateContext())
        {
            await SeedCheckoutCatalogAsync(context);
        }

        var cartId = await CreateCartAsync();
        var email = $"expired-bearer_{Guid.NewGuid():N}@test.com";

        // Testing skips lifetime validation (Program.cs), so this factory re-enables it —
        // the production configuration — to exercise the exact expired-bearer failure
        // mode: a structurally valid, correctly signed customer token whose exp has passed.
        using var factory = CreateFactory().WithWebHostBuilder(builder =>
            builder.ConfigureServices(services =>
                services.PostConfigure<JwtBearerOptions>(
                    JwtBearerDefaults.AuthenticationScheme,
                    options => options.TokenValidationParameters.ValidateLifetime = true)));
        using var client = factory.CreateClient();

        var request = new HttpRequestMessage(HttpMethod.Post, $"/api/storefront/orders?subdomain={StoreSubdomain}")
        {
            Content = JsonContent.Create(new CreateOrderRequest
            {
                CartId = cartId,
                CustomerName = "Expired Bearer Shopper",
                CustomerEmail = email,
                FulfillmentMethod = "Pickup"
            })
        };
        request.Headers.Authorization = new("Bearer", MintExpiredCustomerAccessToken());

        var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);

        await using var verification = _fixture.CreateContext();
        Assert.Empty(await verification.EcommerceOrders.AsNoTracking()
            .Where(o => o.CustomerEmail == email)
            .ToListAsync());
    }

    // ── 1.4 order detail + pay-now (spec-customer-order-detail-pay-145) ──

    [Fact]
    public async Task OrderDetail_ReturnsOwnedOrderWithItems_AndHidesForeignAndUnknownIds()
    {
        var email = $"detail_{Guid.NewGuid():N}@test.com";
        var now = DateTime.UtcNow;

        var auth = await RegisterAsync(email);

        Guid ownedOrderId;
        Guid strangerOrderId;
        await using (var context = _fixture.CreateContext())
        {
            await SeedStoresAsync(context);
            var customerId = await context.Customers.AsNoTracking()
                .Where(c => c.Email == email)
                .Select(c => c.Id)
                .SingleAsync();

            var owned = new EcommerceOrder(Guid.NewGuid(), StoreId, Guid.NewGuid(), null!, "Detail Customer", email, null,
                FulfillmentMethod.Delivery, "Line1", "Line2", "City", "State", "1234", null, 22m, 3.5m, 25.5m, now);
            owned.Items =
            [
                new EcommerceOrderItem(Guid.NewGuid(), Guid.NewGuid(), "Manzanas", "7770102", 10m, 2m, 0.175m, 20m, 3.5m, 23.5m),
                new EcommerceOrderItem(Guid.NewGuid(), Guid.NewGuid(), "Pan", "7770103", 2m, 1m, 0m, 2m, 0m, 2m)
            ];
            owned.SetCustomer(customerId);
            await context.EcommerceOrders.AddAsync(owned);

            var stranger = new EcommerceOrder(Guid.NewGuid(), StoreId, Guid.NewGuid(), null!, "Stranger", "stranger-detail@test.com", null,
                FulfillmentMethod.Pickup, null, null, null, null, null, null, 3m, 0.3m, 3.3m, now);
            await context.EcommerceOrders.AddAsync(stranger);

            await context.SaveChangesAsync();
            ownedOrderId = owned.Id;
            strangerOrderId = stranger.Id;
        }

        var response = await SendAuthorizedAsync(HttpMethod.Get, $"/api/account/orders/{ownedOrderId}", auth.AccessToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var payload = await response.Content.ReadAsStringAsync();
        var detail = JsonSerializer.Deserialize<CustomerOrderDetailDto>(payload, JsonOptions);
        Assert.NotNull(detail);
        Assert.Equal(ownedOrderId, detail.Id);
        Assert.Equal("Checkout Store", detail.StoreName);
        Assert.Equal(StoreSubdomain, detail.StoreSubdomain);
        Assert.Equal("PendingPayment", detail.Status);
        Assert.Equal("Pending", detail.PaymentStatus);
        Assert.Equal("Card", detail.PaymentMethod);
        Assert.Equal("Delivery", detail.FulfillmentMethod);
        Assert.Equal(22m, detail.SubTotal);
        Assert.Equal(3.5m, detail.TaxTotal);
        Assert.Equal(25.5m, detail.Total);
        Assert.Null(detail.PaidAt);
        Assert.Equal(2, detail.Items.Count);
        Assert.Contains(detail.Items, i => i.ProductName == "Manzanas" && i.UnitPrice == 10m && i.Quantity == 2m);
        // The anonymous OrderToken is an access credential for the guest flow — it must
        // never leave the account surface (the session IS the credential here).
        Assert.DoesNotContain("orderToken", payload, StringComparison.OrdinalIgnoreCase);

        // Ownership is proven server-side: foreign and unknown ids are a plain 404.
        Assert.Equal(HttpStatusCode.NotFound,
            (await SendAuthorizedAsync(HttpMethod.Get, $"/api/account/orders/{strangerOrderId}", auth.AccessToken)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await SendAuthorizedAsync(HttpMethod.Get, $"/api/account/orders/{Guid.NewGuid()}", auth.AccessToken)).StatusCode);
    }

    [Fact]
    public async Task OrderDetail_RequiresCustomerSession()
    {
        // anonymous → 401
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await _client.GetAsync($"/api/account/orders/{Guid.NewGuid()}")).StatusCode);

        var staffToken = await LoginStaffAsync();
        Assert.Equal(HttpStatusCode.Forbidden,
            (await SendAuthorizedAsync(HttpMethod.Get, $"/api/account/orders/{Guid.NewGuid()}", staffToken)).StatusCode);
    }

    [Fact]
    public async Task OrderPaymentPreference_PendingCardOrder_ReturnsInitPoint_AndPersistsTransaction()
    {
        var auth = await RegisterAsync($"paynow_{Guid.NewGuid():N}@test.com");
        var orderId = await SeedPendingCardOrderAsync(auth);

        // Same stub-gateway pattern as CardPaymentControllerTests: the gateway is the
        // only external dependency; everything else is the real request pipeline.
        using var factory = CreateFactory().WithWebHostBuilder(builder =>
            builder.ConfigureServices(services =>
                services.AddScoped<IMercadoPagoGateway>(_ => new StubPreferenceGateway())));
        using var client = factory.CreateClient();

        var request = new HttpRequestMessage(HttpMethod.Post, $"/api/account/orders/{orderId}/payment-preference");
        Authorize(request, auth.AccessToken);
        var response = await SendWithFreshAntiforgeryTokenAsync(client, request, auth.AccessToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var preference = await response.Content.ReadFromJsonAsync<PaymentPreferenceResponse>(JsonOptions);
        Assert.NotNull(preference);
        Assert.Equal(StubPreferenceGateway.DefaultInitPoint, preference.InitPoint);
        Assert.Equal(StubPreferenceGateway.DefaultPreferenceId, preference.PreferenceId);

        await using var verification = _fixture.CreateContext();
        var transaction = await verification.PaymentTransactions.AsNoTracking()
            .SingleAsync(t => t.EcommerceOrderId == orderId);
        Assert.Equal(PaymentStatus.Pending, transaction.Status);
        Assert.Equal(StubPreferenceGateway.DefaultPreferenceId, transaction.ProviderReference);
    }

    [Fact]
    public async Task OrderPaymentPreference_RequiresAntiforgery()
    {
        var auth = await RegisterAsync($"paynoaf_{Guid.NewGuid():N}@test.com");
        var orderId = await SeedPendingCardOrderAsync(auth);

        var request = new HttpRequestMessage(HttpMethod.Post, $"/api/account/orders/{orderId}/payment-preference");
        request.Headers.Authorization = new("Bearer", auth.AccessToken);
        // No X-CSRF-TOKEN → the mutation never reaches the payment flow.
        var response = await _client.SendAsync(request);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task OrderPaymentPreference_CashOrder_Returns400_WithPickupCopy()
    {
        var auth = await RegisterAsync($"cashpay_{Guid.NewGuid():N}@test.com");
        var orderId = await SeedPendingCardOrderAsync(auth, PaymentMethod.Cash);

        var request = new HttpRequestMessage(HttpMethod.Post, $"/api/account/orders/{orderId}/payment-preference");
        Authorize(request, auth.AccessToken);
        var response = await SendWithFreshAntiforgeryTokenAsync(request, auth.AccessToken);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains("efectivo", body);
    }

    [Fact]
    public async Task OrderPaymentPreference_AlreadyPaidOrder_Returns400()
    {
        var auth = await RegisterAsync($"paidpay_{Guid.NewGuid():N}@test.com");
        var orderId = await SeedPendingCardOrderAsync(auth);

        await using (var context = _fixture.CreateContext())
        {
            var storeId = await context.EcommerceOrders.AsNoTracking()
                .Where(o => o.Id == orderId)
                .Select(o => o.StoreId)
                .SingleAsync();
            await context.PaymentTransactions.AddAsync(new PaymentTransaction(Guid.NewGuid(), storeId, orderId, "MercadoPago", 25.5m, PaymentStatus.Paid, DateTime.UtcNow, providerReference: "settled-pref"));
            await context.SaveChangesAsync();
        }

        var request = new HttpRequestMessage(HttpMethod.Post, $"/api/account/orders/{orderId}/payment-preference");
        Authorize(request, auth.AccessToken);
        var response = await SendWithFreshAntiforgeryTokenAsync(request, auth.AccessToken);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task OrderPaymentPreference_CancelledOrder_Returns400_AndPersistsNoPreference()
    {
        // Review P1 (task-order-detail-pay-now-from-my-orders): a Cancelled order keeps
        // PaymentStatus Pending with no paid transaction, so the cash/paid refusals in
        // IPaymentService never fire — only the PendingPayment gate stops the shopper
        // from paying an order that can never be fulfilled.
        var auth = await RegisterAsync($"cancelpay_{Guid.NewGuid():N}@test.com");
        var orderId = await SeedPendingCardOrderAsync(auth);

        await using (var context = _fixture.CreateContext())
        {
            var order = await context.EcommerceOrders.SingleAsync(o => o.Id == orderId);
            order.TransitionTo(EcommerceOrderStatus.Cancelled);
            await context.SaveChangesAsync();
        }

        var request = new HttpRequestMessage(HttpMethod.Post, $"/api/account/orders/{orderId}/payment-preference");
        Authorize(request, auth.AccessToken);
        var response = await SendWithFreshAntiforgeryTokenAsync(request, auth.AccessToken);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        await using var verification = _fixture.CreateContext();
        Assert.Empty(await verification.PaymentTransactions.AsNoTracking()
            .Where(t => t.EcommerceOrderId == orderId)
            .ToListAsync());
    }

    [Fact]
    public async Task OrderPaymentPreference_ForeignOrUnknownOrder_Returns404()
    {
        var auth = await RegisterAsync($"payforeign_{Guid.NewGuid():N}@test.com");

        Guid strangerOrderId;
        await using (var context = _fixture.CreateContext())
        {
            await SeedStoresAsync(context);
            var stranger = new EcommerceOrder(Guid.NewGuid(), StoreId, Guid.NewGuid(), null!, "Stranger", $"stranger-pay_{Guid.NewGuid():N}@test.com", null,
                FulfillmentMethod.Pickup, null, null, null, null, null, null, 3m, 0.3m, 3.3m, DateTime.UtcNow);
            await context.EcommerceOrders.AddAsync(stranger);
            await context.SaveChangesAsync();
            strangerOrderId = stranger.Id;
        }

        var request = new HttpRequestMessage(HttpMethod.Post, $"/api/account/orders/{strangerOrderId}/payment-preference");
        Authorize(request, auth.AccessToken);
        Assert.Equal(HttpStatusCode.NotFound, (await SendWithFreshAntiforgeryTokenAsync(request, auth.AccessToken)).StatusCode);

        var unknown = new HttpRequestMessage(HttpMethod.Post, $"/api/account/orders/{Guid.NewGuid()}/payment-preference");
        Authorize(unknown, auth.AccessToken);
        Assert.Equal(HttpStatusCode.NotFound, (await SendWithFreshAntiforgeryTokenAsync(unknown, auth.AccessToken)).StatusCode);
    }

    /// <summary>Seeds a pending order owned by the session customer; returns its id.</summary>
    private async Task<Guid> SeedPendingCardOrderAsync(CustomerAuthResponse auth, PaymentMethod paymentMethod = PaymentMethod.Card)
    {
        await using var context = _fixture.CreateContext();
        await SeedStoresAsync(context);
        var customerId = await context.Customers.AsNoTracking()
            .Where(c => c.Email == auth.Customer.Email)
            .Select(c => c.Id)
            .SingleAsync();

        var order = new EcommerceOrder(Guid.NewGuid(), StoreId, Guid.NewGuid(), null!, "Pay Now Customer", auth.Customer.Email, null,
            FulfillmentMethod.Pickup, null, null, null, null, null, null, 22m, 3.5m, 25.5m, DateTime.UtcNow,
            paymentMethod: paymentMethod);
        order.SetCustomer(customerId);
        await context.EcommerceOrders.AddAsync(order);
        await context.SaveChangesAsync();
        return order.Id;
    }

    private sealed class StubPreferenceGateway : IMercadoPagoGateway
    {
        public const string DefaultInitPoint = "https://www.mercadopago.com.ar/checkout/v1/redirect?pref_id=account-pref";
        public const string DefaultPreferenceId = "account-pref-id";

        public string GetPublicKey() => "TEST_PUBLIC_KEY";

        public Task<MercadoPagoPreferenceResult> CreatePreferenceAsync(Guid storeId, MercadoPagoPreferenceRequest request, CancellationToken cancellationToken = default)
            => Task.FromResult(new MercadoPagoPreferenceResult
            {
                InitPoint = DefaultInitPoint,
                PreferenceId = DefaultPreferenceId
            });


        public Task<MercadoPagoPreferenceResult?> GetPreferenceAsync(Guid storeId, string preferenceId, CancellationToken cancellationToken = default)
            => Task.FromResult<MercadoPagoPreferenceResult?>(null);

        public Task<MercadoPagoCardPaymentResult> ProcessCardPaymentAsync(Guid storeId, MercadoPagoCardPaymentRequest request, CancellationToken cancellationToken = default)
            => throw new NotImplementedException("Card payments are not exercised by the account pay-now tests.");
    }

    // ── helpers ──

    // Minted with the same test secret/issuer/audience and the customer claims the API
    // issues (JwtTokenGenerator.GenerateCustomerAccessToken) — only the exp sits in the
    // past, so with lifetime validation enabled it fails exactly like an expired bearer.
    private static string MintExpiredCustomerAccessToken()
    {
        const string secret = "ArggonStoresDev_SuperSecret_Key_For_JWT_2026_256bit_MinimumRequired";
        const string issuer = "ArggonStores";
        const string audience = "ArggonStores";

        var claims = new List<Claim>
        {
            new(CustomClaims.UserId, Guid.NewGuid().ToString()),
            new("Username", "expired@test.com"),
            new(CustomClaims.SubjectType, CustomClaims.CustomerSubjectType),
            new(JwtRegisteredClaimNames.Sub, "expired@test.com"),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString())
        };
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret));
        var token = new JwtSecurityToken(
            issuer: issuer,
            audience: audience,
            claims: claims,
            expires: DateTime.UtcNow.AddHours(-1),
            signingCredentials: new SigningCredentials(key, SecurityAlgorithms.HmacSha256));

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private static void Authorize(HttpRequestMessage request, string bearerToken)
    {
        request.Headers.Authorization = new("Bearer", bearerToken);
        request.Headers.Add(AntiforgeryHeader, "pending"); // replaced per-send
    }

    private async Task<CustomerAuthResponse> RegisterAsync(string email)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/account/register")
        {
            Content = JsonContent.Create(new CustomerRegisterRequest
            {
                Email = email,
                Password = StrongPassword,
                FullName = "Test Customer"
            })
        };
        Authorize(request, string.Empty);
        var response = await SendWithFreshAntiforgeryTokenAsync(request);
        response.EnsureSuccessStatusCode();
        var auth = await response.Content.ReadFromJsonAsync<CustomerAuthResponse>();
        Assert.NotNull(auth);
        return auth;
    }

    private async Task<CustomerAuthResponse> LoginAsync(string email)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/account/login")
        {
            Content = JsonContent.Create(new CustomerLoginRequest { Email = email, Password = StrongPassword })
        };
        Authorize(request, string.Empty);
        var response = await SendWithFreshAntiforgeryTokenAsync(request);
        response.EnsureSuccessStatusCode();
        var auth = await response.Content.ReadFromJsonAsync<CustomerAuthResponse>();
        Assert.NotNull(auth);
        return auth;
    }

    private async Task<HttpResponseMessage> SendWithFreshAntiforgeryTokenAsync(HttpRequestMessage request, string? bearerToken = null)
        => await SendWithFreshAntiforgeryTokenAsync(_client, request, bearerToken);

    // Client-parameterized variant for per-test factories (stubbed gateway etc.) —
    // same antiforgery exchange, different HTTP pipeline.
    private async Task<HttpResponseMessage> SendWithFreshAntiforgeryTokenAsync(HttpClient client, HttpRequestMessage request, string? bearerToken = null)
    {
        var token = await GetAntiforgeryTokenAsync(client, bearerToken);
        request.Headers.Remove(AntiforgeryHeader);
        request.Headers.Add(AntiforgeryHeader, token);
        return await client.SendAsync(request);
    }

    private async Task<string> GetAntiforgeryTokenAsync(string? bearerToken = null)
        => await GetAntiforgeryTokenAsync(_client, bearerToken);

    private async Task<string> GetAntiforgeryTokenAsync(HttpClient client, string? bearerToken = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/account/antiforgery/token");
        if (!string.IsNullOrEmpty(bearerToken))
        {
            // The antiforgery token is bound to the authenticated user, so mutations sent
            // with a customer bearer token need a token fetched under the same identity.
            request.Headers.Authorization = new("Bearer", bearerToken);
        }

        var response = await client.SendAsync(request);
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<AntiforgeryTokenResponse>();
        Assert.NotNull(body);
        return body.Token;
    }

    private async Task<HttpResponseMessage> SendAuthorizedAsync(HttpMethod method, string url, string bearerToken)
    {
        using var request = new HttpRequestMessage(method, url);
        request.Headers.Authorization = new("Bearer", bearerToken);
        return await _client.SendAsync(request);
    }

    private async Task<CustomerAddressDto> CreateAddressAsync(string bearerToken, string label, string line1, bool isDefault)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/account/addresses")
        {
            Content = JsonContent.Create(new CustomerAddressRequest
            {
                Label = label,
                Line1 = line1,
                City = "Springfield",
                StateOrProvince = "BSAS",
                IsDefault = isDefault
            })
        };
        Authorize(request, bearerToken);
        var response = await SendWithFreshAntiforgeryTokenAsync(request, bearerToken);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var dto = await response.Content.ReadFromJsonAsync<CustomerAddressDto>(JsonOptions);
        Assert.NotNull(dto);
        return dto;
    }

    private async Task<List<CustomerAddressDto>> ListAddressesAsync(string bearerToken)
    {
        var response = await SendAuthorizedAsync(HttpMethod.Get, "/api/account/addresses", bearerToken);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<List<CustomerAddressDto>>(JsonOptions) ?? [];
    }

    private async Task<string> LoginStaffAsync()
    {
        var response = await _client.PostAsJsonAsync("/api/auth/login", new LoginRequest
        {
            Username = StaffUsername,
            Password = StaffPassword
        });
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<LoginResponse>();
        Assert.NotNull(body);
        return body.AccessToken;
    }

    private static async Task SeedStoresAsync(PosDbContext context)
    {
        var now = DateTime.UtcNow;
        if (!await context.Stores.AnyAsync(s => s.Id == StoreId))
        {
            await context.Stores.AddAsync(new Store(StoreId, "Checkout Store", "1 Main St", null, null, null, null, null, null, StoreSubdomain, now));
        }

        if (!await context.Stores.AnyAsync(s => s.Id == OtherStoreId))
        {
            await context.Stores.AddAsync(new Store(OtherStoreId, "Other Checkout Store", "2 Main St", null, null, null, null, null, null, OtherStoreSubdomain, now));
        }

        await context.SaveChangesAsync();
    }

    private async Task SeedCheckoutCatalogAsync(PosDbContext context)
    {
        var now = DateTime.UtcNow;
        await SeedStoresAsync(context);

        if (!await context.Categories.AnyAsync(c => c.Id == CategoryId))
        {
            await context.Categories.AddAsync(new Category { Id = CategoryId, Name = "Dairy" });
        }

        if (!await context.Products.AnyAsync(p => p.Id == ProductMilkId))
        {
            await context.Products.AddAsync(new Product(ProductMilkId, "7891234567890", "Whole Milk 1L", null, UnitType.Unit, 0.10m, CategoryId, now, true));
        }

        if (!await context.StoreProducts.AnyAsync(sp => sp.StoreId == StoreId && sp.ProductId == ProductMilkId))
        {
            await context.StoreProducts.AddAsync(new StoreProduct
            {
                Id = Guid.NewGuid(),
                StoreId = StoreId,
                ProductId = ProductMilkId,
                AddedAt = now,
                IsActive = true
            });
        }

        if (!await context.StoreInventories.AnyAsync(si => si.StoreId == StoreId && si.ProductId == ProductMilkId))
        {
            await context.StoreInventories.AddAsync(new StoreInventory(Guid.NewGuid(), StoreId, ProductMilkId, 100m, 10, now));
        }

        if (!await context.StoreProductPrices.AnyAsync(p => p.StoreId == StoreId && p.ProductId == ProductMilkId))
        {
            await context.StoreProductPrices.AddAsync(new StoreProductPrice
            {
                Id = Guid.NewGuid(),
                StoreId = StoreId,
                ProductId = ProductMilkId,
                Price = 3.99m,
                UpdatedAt = now
            });
        }

        await context.SaveChangesAsync();
    }

    private async Task<Guid> CreateCartAsync()
    {
        var response = await _client.PostAsJsonAsync(
            $"/api/storefront/carts?subdomain={StoreSubdomain}",
            new CreateOrUpdateCartRequest
            {
                Items = [new CartLineRequest { ProductId = ProductMilkId, Quantity = 1m }]
            });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var cart = await response.Content.ReadFromJsonAsync<PublicCartDto>(JsonOptions);
        Assert.NotNull(cart);
        return cart.Id;
    }
}
