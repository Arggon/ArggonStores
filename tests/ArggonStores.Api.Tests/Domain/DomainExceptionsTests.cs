using ArggonStores.Domain.Exceptions;

namespace ArggonStores.Tests.Domain;

public class DomainExceptionsTests
{
    [Fact]
    public void DomainValidationException_WithMessage_SetsMessage()
    {
        var ex = new DomainValidationException("Domain validation failed");

        Assert.Equal("Domain validation failed", ex.Message);
        Assert.IsAssignableFrom<Exception>(ex);
    }

    [Fact]
    public void DomainValidationException_WithMessageAndInner_SetsBoth()
    {
        var inner = new InvalidOperationException("inner");

        var ex = new DomainValidationException("outer", inner);

        Assert.Equal("outer", ex.Message);
        Assert.Same(inner, ex.InnerException);
    }

    [Fact]
    public void DomainValidationException_Parameterless_Constructs()
    {
        var ex = new DomainValidationException();

        Assert.NotNull(ex);
    }

    [Fact]
    public void OrderNotFoundException_WithMessage_IsCatchableAsDomainValidationException()
    {
        var ex = new OrderNotFoundException("Order not found");

        Assert.Equal("Order not found", ex.Message);
        Assert.IsAssignableFrom<DomainValidationException>(ex);
    }

    [Fact]
    public void OrderNotFoundException_WithMessageAndInner_SetsBoth()
    {
        var inner = new InvalidOperationException("inner");

        var ex = new OrderNotFoundException("Order not found", inner);

        Assert.Equal("Order not found", ex.Message);
        Assert.Same(inner, ex.InnerException);
    }

    [Fact]
    public void CartNotFoundException_WithMessage_IsCatchableAsDomainValidationException()
    {
        var ex = new CartNotFoundException("Cart not found");

        Assert.Equal("Cart not found", ex.Message);
        Assert.IsAssignableFrom<DomainValidationException>(ex);
    }

    [Fact]
    public void CartNotFoundException_WithMessageAndInner_SetsBoth()
    {
        var inner = new InvalidOperationException("inner");

        var ex = new CartNotFoundException("Cart not found", inner);

        Assert.Equal("Cart not found", ex.Message);
        Assert.Same(inner, ex.InnerException);
    }

    [Fact]
    public void InvalidStatusException_WithMessage_IsCatchableAsDomainValidationException()
    {
        var ex = new InvalidStatusException("Invalid status transition");

        Assert.Equal("Invalid status transition", ex.Message);
        Assert.IsAssignableFrom<DomainValidationException>(ex);
    }

    [Fact]
    public void InvalidStatusException_WithMessageAndInner_SetsBoth()
    {
        var inner = new InvalidOperationException("inner");

        var ex = new InvalidStatusException("Invalid status transition", inner);

        Assert.Equal("Invalid status transition", ex.Message);
        Assert.Same(inner, ex.InnerException);
    }
}
