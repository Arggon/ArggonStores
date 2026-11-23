using Microsoft.Extensions.Time.Testing;

namespace ArggonStores.Web.Tests.Services;












public class ToastServiceTest
{
    private readonly FakeTimeProvider _time = new();

    private ToastService CreateService() => new(_time);



    [Fact]
    public void Show_AutoDismissesToast_ExactlyWhenDurationElapses()
    {
        var service = CreateService();
        var onChangeCount = 0;
        service.OnChange += () => onChangeCount++;

        service.Show("Producto agregado al carrito", durationMs: 3000);
        Assert.NotNull(service.Current);
        Assert.Equal(1, onChangeCount);

        _time.Advance(TimeSpan.FromMilliseconds(2999));

        Assert.NotNull(service.Current);
        Assert.Equal(1, onChangeCount);

        _time.Advance(TimeSpan.FromMilliseconds(1));

        Assert.Null(service.Current);
        Assert.Equal(2, onChangeCount);
    }





    [Fact]
    public void Show_FiresOnChangeOnce_AndAutoDismissFiresItAgain()
    {
        var service = CreateService();
        var onChangeCount = 0;
        service.OnChange += () => onChangeCount++;

        service.Show("Pago registrado con éxito");

        Assert.Equal(1, onChangeCount);

        _time.Advance(TimeSpan.FromMilliseconds(5000));

        Assert.Null(service.Current);
        Assert.Equal(2, onChangeCount);
    }




    [Fact]
    public void Show_WithDurationAboveMaximum_AutoDismissesAtMaxAutoDismissMs()
    {
        var service = CreateService();
        var onChangeCount = 0;
        service.OnChange += () => onChangeCount++;

        service.Show("Producto agregado al carrito", durationMs: 30000);

        Assert.NotNull(service.Current);

        _time.Advance(TimeSpan.FromMilliseconds(ToastService.MaxAutoDismissMs - 1));

        Assert.NotNull(service.Current);
        Assert.Equal(1, onChangeCount);

        _time.Advance(TimeSpan.FromMilliseconds(1));

        Assert.Null(service.Current);
        Assert.Equal(2, onChangeCount);
    }




    [Fact]
    public void Show_WithDurationBelowMinimum_AutoDismissesAtMinAutoDismissMs()
    {
        var service = CreateService();
        var onChangeCount = 0;
        service.OnChange += () => onChangeCount++;

        service.Show("Cobro en curso", durationMs: 500);

        Assert.NotNull(service.Current);

        _time.Advance(TimeSpan.FromMilliseconds(ToastService.MinAutoDismissMs - 1));

        Assert.NotNull(service.Current);
        Assert.Equal(1, onChangeCount);

        _time.Advance(TimeSpan.FromMilliseconds(1));

        Assert.Null(service.Current);
        Assert.Equal(2, onChangeCount);
    }




    [Fact]
    public void Show_WithNonPositiveDuration_IsPersistentAndFiresNoDismissNotification()
    {
        var service = CreateService();
        var onChangeCount = 0;
        service.OnChange += () => onChangeCount++;

        service.Show("Escaneá el QR para pagar", durationMs: 0);

        _time.Advance(TimeSpan.FromHours(1));

        Assert.NotNull(service.Current);
        Assert.Equal(1, onChangeCount);

        service.Show("Cobro en curso", durationMs: -100);

        _time.Advance(TimeSpan.FromHours(1));

        Assert.NotNull(service.Current);
        Assert.Equal("Cobro en curso", service.Current.Message);
        Assert.Equal(2, onChangeCount);
    }




    [Fact]
    public void Show_ReplacementRestartsAutoDismissTimer_AndStaleToastDoesNotDismissSuccessor()
    {
        var service = CreateService();
        var onChangeCount = 0;
        service.OnChange += () => onChangeCount++;

        service.Show("Primer producto", durationMs: 3000);
        _time.Advance(TimeSpan.FromMilliseconds(2000));

        service.Show("Segundo producto", durationMs: 3000);
        Assert.Equal(2, onChangeCount);



        _time.Advance(TimeSpan.FromMilliseconds(2000));

        Assert.NotNull(service.Current);
        Assert.Equal("Segundo producto", service.Current.Message);
        Assert.Equal(2, onChangeCount);


        _time.Advance(TimeSpan.FromMilliseconds(1000));

        Assert.Null(service.Current);
        Assert.Equal(3, onChangeCount);
    }

    [Fact]
    public void PauseAutoDismiss_HoldsToast_AndResumeUsesRemainingTime()
    {
        var service = new ToastService(_time);
        service.Show("Producto agregado al carrito.", durationMs: 5000);

        _time.Advance(TimeSpan.FromMilliseconds(2000));
        service.PauseAutoDismiss();
        _time.Advance(TimeSpan.FromMinutes(1));
        Assert.NotNull(service.Current);

        service.ResumeAutoDismiss();
        _time.Advance(TimeSpan.FromMilliseconds(2999));
        Assert.NotNull(service.Current);
        _time.Advance(TimeSpan.FromMilliseconds(1));
        Assert.Null(service.Current);
    }

    [Fact]
    public void ResumeAutoDismiss_FloorsRemainingTimeToOneSecond()
    {
        var service = new ToastService(_time);
        service.Show("Producto agregado al carrito.", durationMs: 2000);

        _time.Advance(TimeSpan.FromMilliseconds(1900));
        service.PauseAutoDismiss();
        service.ResumeAutoDismiss();
        _time.Advance(TimeSpan.FromMilliseconds(999));
        Assert.NotNull(service.Current);
        _time.Advance(TimeSpan.FromMilliseconds(1));
        Assert.Null(service.Current);
    }

    [Fact]
    public void Show_WhilePaused_KeepsReplacementHeld_UntilResume()
    {
        var service = new ToastService(_time);
        service.Show("Primero", durationMs: 5000);
        service.PauseAutoDismiss();

        service.Show("Segundo", durationMs: 5000);
        Assert.True(service.IsAutoDismissPaused);
        _time.Advance(TimeSpan.FromMinutes(1));
        Assert.Equal("Segundo", service.Current?.Message);

        service.ResumeAutoDismiss();
        Assert.False(service.IsAutoDismissPaused);
        _time.Advance(TimeSpan.FromMilliseconds(4999));
        Assert.NotNull(service.Current);
        _time.Advance(TimeSpan.FromMilliseconds(1));
        Assert.Null(service.Current);
    }
}
