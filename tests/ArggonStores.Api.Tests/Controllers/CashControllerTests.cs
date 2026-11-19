using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Shared.CashShift;
using ArggonStores.Tests.Common;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.IdentityModel.Tokens;

namespace ArggonStores.Tests.Controllers;

public class CashControllerTests : IClassFixture<PostgreSqlDatabaseFixture<CashControllerTests>>, IAsyncLifetime
{
    private static readonly Guid StoreAId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid StoreBId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
    private static readonly Guid CashierAUserId = Guid.Parse("11111111-aaaa-aaaa-aaaa-111111111111");
    private static readonly Guid CashierA2UserId = Guid.Parse("22222222-aaaa-aaaa-aaaa-222222222222");
    private static readonly Guid ManagerAUserId = Guid.Parse("33333333-aaaa-aaaa-aaaa-333333333333");
    private static readonly Guid CashierBUserId = Guid.Parse("44444444-bbbb-bbbb-bbbb-444444444444");

    private static readonly DateTime T0 = new(2026, 1, 15, 10, 0, 0, DateTimeKind.Utc);

    private static readonly Guid OpenShiftAId = Guid.Parse("aaaaaaaa-0000-0000-0000-aaaaaaaaaaaa");
    private static readonly Guid ClosedShiftA1Id = Guid.Parse("bbbbbbbb-0000-0000-0000-bbbbbbbbbbbb");
    private static readonly Guid HistoryShiftA1Id = Guid.Parse("cccccccc-0000-0000-0000-cccccccccccc");
    private static readonly Guid HistoryShiftA2Id = Guid.Parse("dddddddd-0000-0000-0000-dddddddddddd");
    private static readonly Guid ShiftB1Id = Guid.Parse("eeeeeeee-0000-0000-0000-eeeeeeeeeeee");

    private readonly PostgreSqlDatabaseFixture<CashControllerTests> _fixture;
    private readonly WebApplicationFactory<Program> _factory;
    private HttpClient _client = null!;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public CashControllerTests(PostgreSqlDatabaseFixture<CashControllerTests> fixture)
    {
        _fixture = fixture;
        _factory = fixture.GetOrCreateFactory("default", () => new IntegrationTestFactory(fixture.ConnectionString));
    }

    public async Task InitializeAsync()
    {
        _client = _factory.CreateClient();
        _client.DefaultRequestHeaders.Add("X-Test-Partition", TestRateLimitPartition.Next());
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
    }

    [Fact]
    public async Task GetShiftReport_CashierOwnShift_Returns200WithSummary()
    {
        await ResetAndSeedAsync();
        SetAuthorization(CashierAUserId, "Cashier", StoreAId);

        var response = await _client.GetAsync($"/api/cash/shifts/{OpenShiftAId}/report");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var report = await response.Content.ReadFromJsonAsync<CashShiftReport>(JsonOptions);
        Assert.NotNull(report);
        Assert.Equal(OpenShiftAId, report!.Shift.Id);
        Assert.Equal("Open", report.Shift.Status);
        Assert.Equal(5, report.Summary.TransactionCount);
        Assert.Equal(40.50m, report.Summary.TotalSales);
        Assert.Equal(40.50m, report.Summary.TotalCashPayments);
        Assert.Equal(0m, report.Summary.TotalCardPayments);
        Assert.Equal(20m, report.Summary.TotalPayIns);
        Assert.Equal(10m, report.Summary.TotalPayOuts);
        Assert.Equal(5m, report.Summary.TotalVoids);
        Assert.Equal(40.50m, report.Summary.AverageSale);
        Assert.Equal(5, report.Transactions.Count);
    }

    [Fact]
    public async Task GetShiftReport_CashierOtherCashiersShift_Returns403()
    {
        await ResetAndSeedAsync();
        SetAuthorization(CashierAUserId, "Cashier", StoreAId);

        var response = await _client.GetAsync($"/api/cash/shifts/{ClosedShiftA1Id}/report");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task GetShifts_NonManagerCashier_Returns403()
    {
        await ResetAndSeedAsync();
        SetAuthorization(CashierAUserId, "Cashier", StoreAId);

        var response = await _client.GetAsync("/api/cash/shifts?page=1&pageSize=20");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task GetShiftReport_ManagerCrossStoreShift_Returns404()
    {
        await ResetAndSeedAsync();
        SetAuthorization(ManagerAUserId, "Manager", StoreAId);

        var response = await _client.GetAsync($"/api/cash/shifts/{ShiftB1Id}/report");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task GetPendingReconciliation_Cashier_Returns403()
    {
        await ResetAndSeedAsync();
        SetAuthorization(CashierAUserId, "Cashier", StoreAId);

        var response = await _client.GetAsync("/api/cash/shifts/pending-reconciliation?page=1&pageSize=20");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task ApproveShift_Cashier_Returns403()
    {
        await ResetAndSeedAsync();
        SetAuthorization(CashierA2UserId, "Cashier", StoreAId);

        var response = await _client.PostAsync($"/api/cash/shifts/{ClosedShiftA1Id}/approve", null);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task AdjustShift_Cashier_Returns403()
    {
        await ResetAndSeedAsync();
        SetAuthorization(CashierA2UserId, "Cashier", StoreAId);

        var response = await _client.PostAsJsonAsync($"/api/cash/shifts/{HistoryShiftA1Id}/adjust", new { });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task GetPendingReconciliation_ManagerOwnStore_ReturnsOnlyPendingClosedShifts()
    {
        await ResetAndSeedAsync();
        SetAuthorization(ManagerAUserId, "Manager", StoreAId);

        var response = await _client.GetAsync("/api/cash/shifts/pending-reconciliation?page=1&pageSize=20");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var result = await response.Content.ReadFromJsonAsync<PaginatedResponse<CashShiftSummary>>(JsonOptions);
        Assert.NotNull(result);
        Assert.Equal(3, result!.TotalCount);
        Assert.Equal(3, result.Items.Count);
        Assert.All(result.Items, item =>
        {
            Assert.Equal("Pending", item.ReconciliationStatus);
            Assert.Equal("Closed", item.Status);
            Assert.Null(item.ApprovedByUserId);
            Assert.Null(item.AdjustedByUserId);
        });
        Assert.Contains(result.Items, item => item.Id == ClosedShiftA1Id);
        Assert.Contains(result.Items, item => item.Id == HistoryShiftA1Id);
        Assert.Contains(result.Items, item => item.Id == HistoryShiftA2Id);
        Assert.DoesNotContain(result.Items, item => item.Id == OpenShiftAId);
        Assert.DoesNotContain(result.Items, item => item.Id == ShiftB1Id);
    }

    [Fact]
    public async Task ApproveShift_ManagerOwnStore_Returns200WithReconciliationFields()
    {
        await ResetAndSeedAsync();
        SetAuthorization(ManagerAUserId, "Manager", StoreAId);

        var response = await _client.PostAsync($"/api/cash/shifts/{ClosedShiftA1Id}/approve", null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var shift = await response.Content.ReadFromJsonAsync<CashShiftSummary>(JsonOptions);
        Assert.NotNull(shift);
        Assert.Equal(ClosedShiftA1Id, shift!.Id);
        Assert.Equal("Approved", shift.ReconciliationStatus);
        Assert.Equal(ManagerAUserId, shift.ApprovedByUserId);
        Assert.NotNull(shift.ApprovedAt);
        Assert.Equal("Cashier A2", shift.CashierName);
    }

    [Fact]
    public async Task AdjustShift_ManagerOwnStore_Returns200WithAdjustedFields()
    {
        await ResetAndSeedAsync();
        SetAuthorization(ManagerAUserId, "Manager", StoreAId);

        var response = await _client.PostAsJsonAsync($"/api/cash/shifts/{HistoryShiftA1Id}/adjust", new
        {
            newClosingBalance = 85m,
            note = "Sobrante de caja"
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var shift = await response.Content.ReadFromJsonAsync<CashShiftSummary>(JsonOptions);
        Assert.NotNull(shift);
        Assert.Equal(HistoryShiftA1Id, shift!.Id);
        Assert.Equal(85m, shift.ClosingBalance);
        Assert.Equal(5m, shift.Difference);
        Assert.Equal("Sobrante de caja", shift.AdjustmentNote);
        Assert.Equal(ManagerAUserId, shift.AdjustedByUserId);
        Assert.NotNull(shift.AdjustedAt);
        Assert.Equal("Pending", shift.ReconciliationStatus);
    }

    [Fact]
    public async Task ApproveShift_ManagerCrossStoreShift_Returns400()
    {
        await ResetAndSeedAsync();
        SetAuthorization(ManagerAUserId, "Manager", StoreAId);

        var response = await _client.PostAsync($"/api/cash/shifts/{ShiftB1Id}/approve", null);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task AdjustShift_ManagerCrossStoreShift_Returns400()
    {
        await ResetAndSeedAsync();
        SetAuthorization(ManagerAUserId, "Manager", StoreAId);

        var response = await _client.PostAsJsonAsync($"/api/cash/shifts/{ShiftB1Id}/adjust", new
        {
            newClosingBalance = 95m,
            note = "Ajuste"
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task GetPendingReconciliation_MissingStoreClaim_ReturnsBadRequestStoreNotFound()
    {
        await ResetAndSeedAsync();
        SetAuthorizationWithoutStore(ManagerAUserId, "Manager");

        var response = await _client.GetAsync("/api/cash/shifts/pending-reconciliation?page=1&pageSize=20");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Equal("Store not found", body);
    }

    [Fact]
    public async Task ApproveShift_UserWithoutStore_ReturnsBadRequestStoreNotFound()
    {
        await ResetAndSeedAsync();
        var unknownUserId = Guid.Parse("ffffffff-ffff-ffff-ffff-ffffffffffff");
        SetAuthorization(unknownUserId, "Manager", StoreAId);

        var response = await _client.PostAsync($"/api/cash/shifts/{ClosedShiftA1Id}/approve", null);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Equal("Store not found", body);
    }

    [Fact]
    public async Task GetShiftReport_ManagerOwnStore_Returns200()
    {
        await ResetAndSeedAsync();
        SetAuthorization(ManagerAUserId, "Manager", StoreAId);

        var response = await _client.GetAsync($"/api/cash/shifts/{ClosedShiftA1Id}/report");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var report = await response.Content.ReadFromJsonAsync<CashShiftReport>(JsonOptions);
        Assert.NotNull(report);
        Assert.Equal(ClosedShiftA1Id, report!.Shift.Id);
        Assert.Equal("Closed", report.Shift.Status);
        Assert.Equal(2, report.Summary.TransactionCount);
        Assert.Equal(25m, report.Summary.TotalSales);
        Assert.Equal(25m, report.Summary.TotalCashPayments);
        Assert.Equal(0m, report.Summary.TotalCardPayments);
        Assert.Equal(25m, report.Summary.AverageSale);
        Assert.Equal(2, report.Transactions.Count);
    }

    [Fact]
    public async Task GetCurrentShift_ReturnsTotalsFromTransactions()
    {
        await ResetAndSeedAsync();
        SetAuthorization(CashierAUserId, "Cashier", StoreAId);

        var response = await _client.GetAsync("/api/cash/current-shift");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var shift = await response.Content.ReadFromJsonAsync<CashShiftResponse>(JsonOptions);
        Assert.NotNull(shift);
        Assert.Equal(OpenShiftAId, shift!.Id);
        Assert.Equal("Open", shift.Status);
        Assert.Equal(5, shift.TransactionCount);
        Assert.Equal(40.50m, shift.TotalSales);
        Assert.Equal(40.50m, shift.TotalCashPayments);
        Assert.Equal(0m, shift.TotalCardPayments);
        Assert.Equal(20m, shift.TotalPayIns);
        Assert.Equal(10m, shift.TotalPayOuts);
        Assert.Equal(5m, shift.TotalVoids);
        Assert.Equal(145.50m, shift.ExpectedBalance);
    }

    [Fact]
    public async Task GetCurrentShift_NoOpenShift_Returns204WithEmptyBody()
    {
        // issue #693: no open shift is an expected empty result, not a 404.
        await ResetAndSeedAsync();
        SetAuthorization(CashierA2UserId, "Cashier", StoreAId);

        var response = await _client.GetAsync("/api/cash/current-shift");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(string.Empty, await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task GetShifts_WithCashierFilter_ReturnsOnlyThatCashiersShifts()
    {
        await ResetAndSeedAsync();
        SetAuthorization(ManagerAUserId, "Manager", StoreAId);

        var response = await _client.GetAsync($"/api/cash/shifts?page=1&pageSize=20&cashierId={CashierA2UserId}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var result = await response.Content.ReadFromJsonAsync<PaginatedResponse<CashShiftSummary>>(JsonOptions);
        Assert.NotNull(result);
        Assert.Equal(2, result!.TotalCount);
        Assert.Equal(2, result.Items.Count);
        Assert.All(result.Items, item => Assert.Equal("Cashier A2", item.CashierName));
    }

    [Fact]
    public async Task GetShifts_WithDateRangeFilter_ReturnsOnlyShiftsInRange()
    {
        await ResetAndSeedAsync();
        SetAuthorization(ManagerAUserId, "Manager", StoreAId);

        var from = Uri.EscapeDataString(T0.AddDays(-6).ToString("o"));
        var to = Uri.EscapeDataString(T0.ToString("o"));
        var response = await _client.GetAsync($"/api/cash/shifts?page=1&pageSize=20&from={from}&to={to}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var result = await response.Content.ReadFromJsonAsync<PaginatedResponse<CashShiftSummary>>(JsonOptions);
        Assert.NotNull(result);
        Assert.Equal(2, result!.TotalCount);
        Assert.All(result.Items, item =>
        {
            Assert.True(item.OpenedAt >= T0.AddDays(-6));
            Assert.True(item.OpenedAt <= T0);
        });
        Assert.Contains(result.Items, item => item.Id == HistoryShiftA1Id);
        Assert.Contains(result.Items, item => item.Id == HistoryShiftA2Id);
        Assert.DoesNotContain(result.Items, item => item.Id == OpenShiftAId);
    }

    // Regression (bug-cash-shifts-date-filter-500s): the manager page binds
    // <input type="date"> values as Unspecified-Kind DateTime and serializes them
    // with ":O" (no designator); Npgsql rejects Unspecified against the timestamptz
    // OpenedAt column and the endpoint returned 500. Every client-sent shape must
    // filter the intended range instead.
    [Theory]
    [InlineData("2026-01-05", "2026-01-10")]
    [InlineData("2026-01-05T00:00:00.0000000", "2026-01-10T00:00:00.0000000")]
    [InlineData("2026-01-05T00:00:00Z", "2026-01-10T00:00:00Z")]
    public async Task GetShifts_WithClientDateShapes_Returns200AndFiltersRange(string from, string to)
    {
        await ResetAndSeedAsync();
        SetAuthorization(ManagerAUserId, "Manager", StoreAId);

        var response = await _client.GetAsync(
            $"/api/cash/shifts?page=1&pageSize=20&from={Uri.EscapeDataString(from)}&to={Uri.EscapeDataString(to)}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var result = await response.Content.ReadFromJsonAsync<PaginatedResponse<CashShiftSummary>>(JsonOptions);
        Assert.NotNull(result);
        Assert.Equal(3, result!.TotalCount);
        Assert.Contains(result.Items, item => item.Id == OpenShiftAId);      // 2026-01-05 10:00 UTC
        Assert.Contains(result.Items, item => item.Id == ClosedShiftA1Id);   // 2026-01-08 10:00 UTC
        Assert.Contains(result.Items, item => item.Id == HistoryShiftA1Id);  // 2026-01-10 10:00 UTC: whole `to` day is included
        Assert.DoesNotContain(result.Items, item => item.Id == ShiftB1Id);   // other store
    }

    [Fact]
    public async Task GetShifts_WithSingleDateOnlyDay_IncludesShiftsOpenedLaterThatDay()
    {
        await ResetAndSeedAsync();
        SetAuthorization(ManagerAUserId, "Manager", StoreAId);

        var response = await _client.GetAsync("/api/cash/shifts?page=1&pageSize=20&from=2026-01-10&to=2026-01-10");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var result = await response.Content.ReadFromJsonAsync<PaginatedResponse<CashShiftSummary>>(JsonOptions);
        Assert.NotNull(result);
        Assert.Equal(1, result!.TotalCount);
        Assert.Equal(HistoryShiftA1Id, Assert.Single(result.Items).Id);
    }

    [Fact]
    public async Task GetShifts_WithFromDateOnly_ExcludesEarlierDays()
    {
        await ResetAndSeedAsync();
        SetAuthorization(ManagerAUserId, "Manager", StoreAId);

        var response = await _client.GetAsync("/api/cash/shifts?page=1&pageSize=20&from=2026-01-06&to=2026-01-10");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var result = await response.Content.ReadFromJsonAsync<PaginatedResponse<CashShiftSummary>>(JsonOptions);
        Assert.NotNull(result);
        Assert.Equal(2, result!.TotalCount);
        Assert.Contains(result.Items, item => item.Id == ClosedShiftA1Id);
        Assert.Contains(result.Items, item => item.Id == HistoryShiftA1Id);
        Assert.DoesNotContain(result.Items, item => item.Id == OpenShiftAId);
    }

    // ── Store-local day bounds (task storelocal-bounds-siblings, spec
    //    cash-management-026): the shift history applies the same convention
    //    as the sales-history date filter — with a configured store timezone
    //    the picked from/to calendar dates are store-local wall clock. ──

    private static readonly Guid LateEveningShiftAId = Guid.Parse("11111111-0000-0000-0000-111111111111");

    [Fact]
    public async Task GetShifts_WithStoreTimezone_LateEveningShiftStaysUnderItsLocalDay()
    {
        // America/Argentina/Buenos_Aires is fixed UTC-3: a shift opened at
        // 2026-03-06 02:30 UTC is 23:30 of 2026-03-05 store-local. Under the
        // legacy UTC-day expansion the shift landed on the neighbor UTC day
        // and vanished when filtering the shift history by its local day.
        await ResetAndSeedAsync();
        await using var context = _fixture.CreateContext();

        var settings = new StoreSettings(Guid.NewGuid(), StoreAId);
        settings.UpdateTimezone("America/Argentina/Buenos_Aires");
        context.StoreSettings.Add(settings);

        context.CashShifts.Add(new CashShift
        {
            Id = LateEveningShiftAId,
            StoreId = StoreAId,
            CashierId = CashierAUserId,
            OpenedAt = new DateTime(2026, 3, 6, 2, 30, 0, DateTimeKind.Utc),
            ClosedAt = new DateTime(2026, 3, 6, 10, 30, 0, DateTimeKind.Utc),
            OpeningBalance = 0m,
            ClosingBalance = 0m,
            ExpectedBalance = 0m,
            Difference = 0m,
            Status = CashShiftStatus.Closed,
        });
        await context.SaveChangesAsync();

        SetAuthorization(ManagerAUserId, "Manager", StoreAId);

        var ownDay = await _client.GetAsync("/api/cash/shifts?page=1&pageSize=20&from=2026-03-05&to=2026-03-05");
        Assert.Equal(HttpStatusCode.OK, ownDay.StatusCode);
        var ownDayResult = await ownDay.Content.ReadFromJsonAsync<PaginatedResponse<CashShiftSummary>>(JsonOptions);
        Assert.NotNull(ownDayResult);
        Assert.Contains(ownDayResult!.Items, item => item.Id == LateEveningShiftAId);

        // The neighbor local days on both sides exclude it: the day bounds are
        // contiguous (the shift belongs to its local day only).
        var previousDay = await _client.GetAsync("/api/cash/shifts?page=1&pageSize=20&from=2026-03-04&to=2026-03-04");
        Assert.Equal(HttpStatusCode.OK, previousDay.StatusCode);
        var previousDayResult = await previousDay.Content.ReadFromJsonAsync<PaginatedResponse<CashShiftSummary>>(JsonOptions);
        Assert.NotNull(previousDayResult);
        Assert.DoesNotContain(previousDayResult!.Items, item => item.Id == LateEveningShiftAId);

        var nextDay = await _client.GetAsync("/api/cash/shifts?page=1&pageSize=20&from=2026-03-06&to=2026-03-06");
        Assert.Equal(HttpStatusCode.OK, nextDay.StatusCode);
        var nextDayResult = await nextDay.Content.ReadFromJsonAsync<PaginatedResponse<CashShiftSummary>>(JsonOptions);
        Assert.NotNull(nextDayResult);
        Assert.DoesNotContain(nextDayResult!.Items, item => item.Id == LateEveningShiftAId);
    }

    private async Task ResetAndSeedAsync()
    {
        await _fixture.ResetDatabaseAsync();
        await using var context = _fixture.CreateContext();
        await SeedTestDataAsync(context);
    }

    private void SetAuthorization(Guid userId, string role, Guid storeId)
    {
        SetAuthorization(userId, role, (Guid?)storeId);
    }

    private void SetAuthorization(Guid userId, string role, Guid? storeId)
    {
        var token = GenerateTestToken(userId, role, storeId);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
    }

    private void SetAuthorizationWithoutStore(Guid userId, string role)
    {
        SetAuthorization(userId, role, (Guid?)null);
    }

    private static string GenerateTestToken(Guid userId, string role, Guid? storeId)
    {
        const string secret = "ArggonStoresDev_SuperSecret_Key_For_JWT_2026_256bit_MinimumRequired";
        const string issuer = "ArggonStores";
        const string audience = "ArggonStores";

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var claims = new List<Claim>
        {
            new("UserId", userId.ToString()),
            new("Username", $"test-{userId:N}"),
            new(ClaimTypes.Role, role),
            new(JwtRegisteredClaimNames.Sub, userId.ToString()),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString())
        };

        if (storeId.HasValue)
        {
            claims.Add(new Claim("StoreId", storeId.Value.ToString()));
        }

        var token = new JwtSecurityToken(
            issuer: issuer,
            audience: audience,
            claims: claims,
            expires: DateTime.UtcNow.AddHours(1),
            signingCredentials: credentials);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private static async Task SeedTestDataAsync(PosDbContext context)
    {
        var storeA = new Store(StoreAId, "Store A", "123 Store A Ave", null, null, null, null, null, null, "store-a", T0);
        var storeB = new Store(StoreBId, "Store B", "456 Store B Blvd", null, null, null, null, null, null, "store-b", T0);

        var cashierA = new User
        {
            Id = CashierAUserId,
            Username = "cashier-a",
            PasswordHash = BCrypt.Net.BCrypt.HashPassword("Cashier123!"),
            FullName = "Cashier A",
            Role = UserRole.Cashier,
            StoreId = StoreAId,
            IsActive = true,
            CreatedAt = T0
        };

        var cashierA2 = new User
        {
            Id = CashierA2UserId,
            Username = "cashier-a2",
            PasswordHash = BCrypt.Net.BCrypt.HashPassword("Cashier123!"),
            FullName = "Cashier A2",
            Role = UserRole.Cashier,
            StoreId = StoreAId,
            IsActive = true,
            CreatedAt = T0
        };

        var managerA = new User
        {
            Id = ManagerAUserId,
            Username = "manager-a",
            PasswordHash = BCrypt.Net.BCrypt.HashPassword("Manager123!"),
            FullName = "Manager A",
            Role = UserRole.Manager,
            StoreId = StoreAId,
            IsActive = true,
            CreatedAt = T0
        };

        var cashierB = new User
        {
            Id = CashierBUserId,
            Username = "cashier-b",
            PasswordHash = BCrypt.Net.BCrypt.HashPassword("Cashier123!"),
            FullName = "Cashier B",
            Role = UserRole.Cashier,
            StoreId = StoreBId,
            IsActive = true,
            CreatedAt = T0
        };

        await context.Stores.AddRangeAsync(storeA, storeB);
        await context.Users.AddRangeAsync(cashierA, cashierA2, managerA, cashierB);

        await context.CashShifts.AddRangeAsync(
            new CashShift
            {
                Id = OpenShiftAId,
                StoreId = StoreAId,
                CashierId = CashierAUserId,
                OpenedAt = T0.AddDays(-10),
                OpeningBalance = 100m,
                ExpectedBalance = 145.50m,
                Status = CashShiftStatus.Open,
                Notes = "Open shift for cashier A",
                Transactions =
                [
                    new CashTransaction
                    {
                        Id = Guid.NewGuid(),
                        CashShiftId = OpenShiftAId,
                        Type = CashTransactionType.Opening,
                        Amount = 100m,
                        CreatedAt = T0.AddDays(-10),
                        Notes = "Apertura"
                    },
                    new CashTransaction
                    {
                        Id = Guid.NewGuid(),
                        CashShiftId = OpenShiftAId,
                        Type = CashTransactionType.Sale,
                        Amount = 40.50m,
                        ReferenceType = "Sale",
                        ReferenceId = Guid.Parse("99999999-0000-0000-0000-999999999991"),
                        CreatedAt = T0.AddDays(-9),
                        Notes = "cash"
                    },
                    new CashTransaction
                    {
                        Id = Guid.NewGuid(),
                        CashShiftId = OpenShiftAId,
                        Type = CashTransactionType.PayIn,
                        Amount = 20m,
                        CreatedAt = T0.AddDays(-8),
                        Notes = "Deposito"
                    },
                    new CashTransaction
                    {
                        Id = Guid.NewGuid(),
                        CashShiftId = OpenShiftAId,
                        Type = CashTransactionType.Withdrawal,
                        Amount = 10m,
                        CreatedAt = T0.AddDays(-7),
                        Notes = "Retiro"
                    },
                    new CashTransaction
                    {
                        Id = Guid.NewGuid(),
                        CashShiftId = OpenShiftAId,
                        Type = CashTransactionType.Void,
                        Amount = 5m,
                        ReferenceType = "Sale",
                        ReferenceId = Guid.Parse("99999999-0000-0000-0000-999999999992"),
                        CreatedAt = T0.AddDays(-6),
                        Notes = "Venta anulada"
                    }
                ]
            },
            new CashShift
            {
                Id = ClosedShiftA1Id,
                StoreId = StoreAId,
                CashierId = CashierA2UserId,
                OpenedAt = T0.AddDays(-7),
                ClosedAt = T0.AddDays(-6),
                OpeningBalance = 50m,
                ClosingBalance = 75m,
                ExpectedBalance = 75m,
                Difference = 0m,
                Status = CashShiftStatus.Closed,
                Notes = "Closed shift for cashier A2",
                Transactions =
                [
                    new CashTransaction
                    {
                        Id = Guid.NewGuid(),
                        CashShiftId = ClosedShiftA1Id,
                        Type = CashTransactionType.Opening,
                        Amount = 50m,
                        CreatedAt = T0.AddDays(-7),
                        Notes = "Apertura"
                    },
                    new CashTransaction
                    {
                        Id = Guid.NewGuid(),
                        CashShiftId = ClosedShiftA1Id,
                        Type = CashTransactionType.Sale,
                        Amount = 25m,
                        ReferenceType = "Sale",
                        ReferenceId = Guid.Parse("99999999-0000-0000-0000-999999999993"),
                        CreatedAt = T0.AddDays(-7),
                        Notes = "cash"
                    }
                ]
            },
            new CashShift
            {
                Id = HistoryShiftA1Id,
                StoreId = StoreAId,
                CashierId = CashierAUserId,
                OpenedAt = T0.AddDays(-5),
                ClosedAt = T0.AddDays(-4),
                OpeningBalance = 80m,
                ClosingBalance = 80m,
                ExpectedBalance = 80m,
                Difference = 0m,
                Status = CashShiftStatus.Closed,
                Notes = "History shift for cashier A",
                Transactions =
                [
                    new CashTransaction
                    {
                        Id = Guid.NewGuid(),
                        CashShiftId = HistoryShiftA1Id,
                        Type = CashTransactionType.Opening,
                        Amount = 80m,
                        CreatedAt = T0.AddDays(-5),
                        Notes = "Apertura"
                    }
                ]
            },
            new CashShift
            {
                Id = HistoryShiftA2Id,
                StoreId = StoreAId,
                CashierId = CashierA2UserId,
                OpenedAt = T0.AddDays(-3),
                ClosedAt = T0.AddDays(-2),
                OpeningBalance = 60m,
                ClosingBalance = 60m,
                ExpectedBalance = 60m,
                Difference = 0m,
                Status = CashShiftStatus.Closed,
                Notes = "History shift for cashier A2",
                Transactions =
                [
                    new CashTransaction
                    {
                        Id = Guid.NewGuid(),
                        CashShiftId = HistoryShiftA2Id,
                        Type = CashTransactionType.Opening,
                        Amount = 60m,
                        CreatedAt = T0.AddDays(-3),
                        Notes = "Apertura"
                    }
                ]
            },
            new CashShift
            {
                Id = ShiftB1Id,
                StoreId = StoreBId,
                CashierId = CashierBUserId,
                OpenedAt = T0.AddDays(-2),
                ClosedAt = T0.AddDays(-1),
                OpeningBalance = 90m,
                ClosingBalance = 90m,
                ExpectedBalance = 90m,
                Difference = 0m,
                Status = CashShiftStatus.Closed,
                Notes = "Closed shift for cashier B",
                Transactions =
                [
                    new CashTransaction
                    {
                        Id = Guid.NewGuid(),
                        CashShiftId = ShiftB1Id,
                        Type = CashTransactionType.Opening,
                        Amount = 90m,
                        CreatedAt = T0.AddDays(-2),
                        Notes = "Apertura"
                    }
                ]
            });

        await context.SaveChangesAsync();
    }
}
