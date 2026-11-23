using Microsoft.AspNetCore.Components;

namespace ArggonStores.Web.Helpers;















public sealed class PendingFocus
{
    private bool pending;






    public static PendingFocus Requested() => new() { pending = true };



    public void Request() => pending = true;






    public Task RunAsync(ElementReference element) => RunAsync(() => element.FocusAsync().AsTask());






    public async Task RunAsync(Func<Task> focus)
    {
        if (!pending)
        {
            return;
        }

        pending = false;
        await focus();
    }
}
