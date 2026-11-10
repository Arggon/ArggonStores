using ArggonStores.Shared.Billing;

namespace ArggonStores.Web.Tests.Services;

/// <summary>B1: the scoped WASM cache must not keep store A's CUIT/DNI after logout or a store switch.</summary>
public class ReceptorBillingStateTest
{
    [Fact]
    public async Task LogoutThenLogin_ClearsCachedProfile_AndRefetches()
    {
        var api = new FakeReceptorBillingClient
        {
            Profile = () => ReceptorLoad<ReceptorProfileDto>.Ok(StoreProfile("20123456786", "Kiosco A")),
        };
        var auth = new FakeAuthState();
        auth.SetSession("store-a", authenticated: true);
        var state = new ReceptorBillingState(api, auth);

        await state.EnsureProfileAsync();
        Assert.Equal("20123456786", state.Profile!.DocNro);
        Assert.Equal("Kiosco A", state.Profile.Name);
        var callsAfterFirstLoad = api.ProfileCalls;

        await auth.Logout();
        Assert.Null(state.Profile);
        Assert.Null(state.ProfileStatus);
        Assert.False(state.IsComplete);

        api.Profile = () => ReceptorLoad<ReceptorProfileDto>.Ok(StoreProfile("20999999991", "Kiosco A relogin"));
        auth.SetSession("store-a", authenticated: true);
        await state.EnsureProfileAsync();
        Assert.Equal("20999999991", state.Profile!.DocNro);
        Assert.Equal("Kiosco A relogin", state.Profile.Name);
        Assert.True(api.ProfileCalls > callsAfterFirstLoad);
    }

    [Fact]
    public async Task StoreSwitch_ClearsAndReloadsPerStore()
    {
        var api = new FakeReceptorBillingClient
        {
            Profile = () => ReceptorLoad<ReceptorProfileDto>.Ok(StoreProfile("20123456786", "Tienda A")),
        };
        var auth = new FakeAuthState();
        auth.SetSession("store-a", authenticated: true);
        var state = new ReceptorBillingState(api, auth);

        await state.EnsureProfileAsync();
        Assert.Equal("20123456786", state.Profile!.DocNro);
        var callsAfterA = api.ProfileCalls;

        api.Profile = () => ReceptorLoad<ReceptorProfileDto>.Ok(StoreProfile("20333333339", "Tienda B"));
        auth.SetSession("store-b", authenticated: true);
        Assert.Null(state.Profile);
        Assert.Null(state.ProfileStatus);

        await state.EnsureProfileAsync();
        Assert.Equal("20333333339", state.Profile!.DocNro);
        Assert.Equal("Tienda B", state.Profile.Name);
        Assert.True(api.ProfileCalls > callsAfterA);
    }

    [Fact]
    public async Task TokenRefresh_SameStoreAndAuth_DoesNotClearCache()
    {
        var api = new FakeReceptorBillingClient
        {
            Profile = () => ReceptorLoad<ReceptorProfileDto>.Ok(StoreProfile("20123456786", "Kiosco A")),
        };
        var auth = new FakeAuthState();
        auth.SetSession("store-a", authenticated: true);
        var state = new ReceptorBillingState(api, auth);

        await state.EnsureProfileAsync();
        var calls = api.ProfileCalls;
        var profile = state.Profile;

        auth.AccessToken = "rotated-access-token";
        auth.RaiseChange();
        Assert.Same(profile, state.Profile);

        await state.EnsureProfileAsync();
        Assert.Equal(calls, api.ProfileCalls);
        Assert.Equal("20123456786", state.Profile!.DocNro);
    }

    [Fact]
    public async Task InFlightStoreALoad_SwitchToB_DoesNotApplyStoreAProfile()
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var api = new FakeReceptorBillingClient
        {
            ProfileGate = gate,
            Profile = () => ReceptorLoad<ReceptorProfileDto>.Ok(StoreProfile("20123456786", "Tienda A")),
        };
        var auth = new FakeAuthState();
        auth.SetSession("store-a", authenticated: true);
        var state = new ReceptorBillingState(api, auth);

        var loadA = state.EnsureProfileAsync();
        for (var i = 0; i < 200 && api.ProfileCalls == 0; i++)
            await Task.Delay(5);
        Assert.True(api.ProfileCalls >= 1);

        api.Profile = () => ReceptorLoad<ReceptorProfileDto>.Ok(StoreProfile("20333333339", "Tienda B"));
        api.ProfileGate = null;
        auth.SetSession("store-b", authenticated: true);
        Assert.Null(state.Profile);

        var loadB = state.EnsureProfileAsync();
        gate.SetResult();
        await loadA;
        await loadB;

        Assert.NotEqual("20123456786", state.Profile?.DocNro);
        Assert.Equal("20333333339", state.Profile!.DocNro);
        Assert.Equal("Tienda B", state.Profile.Name);
    }

    private static ReceptorProfileDto StoreProfile(string docNro, string name)
    {
        var profile = FakeReceptorBillingClient.CompleteProfile();
        profile.DocNro = docNro;
        profile.Name = name;
        return profile;
    }
}
