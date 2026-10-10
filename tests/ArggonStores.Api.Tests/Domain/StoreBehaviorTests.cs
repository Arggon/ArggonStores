using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Exceptions;

namespace ArggonStores.Tests.Domain;

public class StoreBehaviorTests
{
    // ── Update: FooterMessage ─────────────────────────────────────────

    private static Store CreateStore() =>
        new(Guid.NewGuid(), "Main Store", "123 Main St", null, null, null, null, null, null, "main", DateTime.UtcNow);

    [Fact]
    public void Update_WithFooterMessage_SetsFooterMessage()
    {
        var store = CreateStore();

        store.Update(null, null, null, null, null, null, null, null, null, "Gracias por su compra");

        Assert.Equal("Gracias por su compra", store.FooterMessage);
    }

    [Fact]
    public void Update_WithEmptyFooterMessage_LeavesFooterMessageUnchanged()
    {
        var store = CreateStore();
        store.Update(null, null, null, null, null, null, null, null, null, "Gracias por su compra");

        store.Update(null, null, null, null, null, null, null, null, null, null);

        Assert.Equal("Gracias por su compra", store.FooterMessage);
    }

    [Fact]
    public void Update_WithFooterMessageOver500Chars_Throws()
    {
        var store = CreateStore();

        var ex = Assert.Throws<DomainValidationException>(() =>
            store.Update(null, null, null, null, null, null, null, null, null, new string('x', 501)));

        Assert.Equal("Store footer message must be at most 500 characters long.", ex.Message);
        Assert.Null(store.FooterMessage);
    }
}
