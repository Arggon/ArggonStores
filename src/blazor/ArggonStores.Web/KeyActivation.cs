using Microsoft.AspNetCore.Components.Web;

namespace ArggonStores.Web;















public static class KeyActivation
{
    public static bool IsActivationKey(KeyboardEventArgs e) => e.Key is "Enter" or " ";
}
