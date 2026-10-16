using Microsoft.AspNetCore.Components;
using ArggonStores.Web.Services;
using ArggonStores.Web.Services.Abstractions;

namespace ArggonStores.Web.Components;

public partial class RoleProtectedRoute : ComponentBase
{
    [Parameter]
    public RenderFragment? ChildContent { get; set; }

    [Parameter]
    public string RequiredRole { get; set; } = string.Empty;

    [Parameter]
    public string RedirectTo { get; set; } = "/pos"; // POS moved off the root (task-root-opens-marketplace)

    [Inject]
    private IAuthState AuthState { get; set; } = default!;

    [Inject]
    private NavigationManager Navigation { get; set; } = default!;

    protected override void OnInitialized()
    {
        if (!AuthState.IsAuthenticated)
        {
            Navigation.NavigateTo(AppRoutes.Login);
            return;
        }

        if (AuthState.User != null && AuthState.User.Role != RequiredRole)
        {
            Navigation.NavigateTo(RedirectTo);
            return;
        }
    }
}
