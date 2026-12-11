using ArggonStores.Domain.Entities;

namespace ArggonStores.Tests.Domain;

public class StoreSellerIdentityTests
{
    private static Store CompleteStore()
    {
        var store = new Store(
            Guid.NewGuid(), "Tienda Central", "Av. Siempreviva 742", null,
            "hola@tiendacentral.test", null, null, null, null, "tienda-central", DateTime.UtcNow);
        store.UpdateFiscalData("20-12345678-6", "Tienda Central S.R.L.", null, null, null);
        return store;
    }

    [Fact]
    public void AStoreWithNameAddressEmailAndCuitHasNoMissingSellerFields()
    {
        var store = CompleteStore();

        Assert.Empty(store.MissingSellerIdentityFields());
    }

    [Fact]
    public void ThePublicNameAloneSatisfiesTheProviderNameRequirement()
    {
        var store = CompleteStore();
        store.UpdateFiscalData(null, "", null, null, null);

        Assert.Empty(store.MissingSellerIdentityFields());
    }

    [Fact]
    public void MissingCuitIsListedAlone()
    {
        var store = CompleteStore();
        store.UpdateFiscalData("", null, null, null, null);

        var missing = store.MissingSellerIdentityFields();

        Assert.Equal(["CUIT"], missing);
    }

    [Fact]
    public void MissingEmailAndAddressAreListedTogether()
    {
        var store = new Store(
            Guid.NewGuid(), "Tienda Central", "", null, null, null, null, null, null, "tienda-central", DateTime.UtcNow);
        store.UpdateFiscalData("20-12345678-6", null, null, null, null);

        var missing = store.MissingSellerIdentityFields();

        Assert.Equal(["Domicilio", "Correo de contacto"], missing);
    }

    [Fact]
    public void BlankNameAndLegalNameListsTheProviderNameRequirement()
    {
        var store = new Store(
            Guid.NewGuid(), "", "Av. Siempreviva 742", null, "hola@tiendacentral.test", null, null, null, null, "tienda-central", DateTime.UtcNow);
        store.UpdateFiscalData("20-12345678-6", " ", null, null, null);

        var missing = store.MissingSellerIdentityFields();

        Assert.Equal(["Razón social o nombre del proveedor"], missing);
    }

    [Fact]
    public void EveryMissingFieldIsListedInAStableOrder()
    {
        var store = new Store(
            Guid.NewGuid(), " ", "", null, "", null, null, null, null, "tienda-vacia", DateTime.UtcNow);

        var missing = store.MissingSellerIdentityFields();

        Assert.Equal(
            ["Razón social o nombre del proveedor", "CUIT", "Domicilio", "Correo de contacto"],
            missing);
    }
}
