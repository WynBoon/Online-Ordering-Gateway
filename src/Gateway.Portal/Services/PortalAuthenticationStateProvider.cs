using System.Security.Claims;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;

namespace Gateway.Portal.Services;

// The portal root is an interactive Blazor circuit. HttpContext is gone by the
// time that circuit renders, so the signed-in user has to be carried across
// from the prerender via persistent component state.
public sealed class PortalAuthenticationStateProvider : AuthenticationStateProvider, IDisposable
{
    private const string PersistenceKey = "portal-auth";
    private readonly PersistentComponentState _state;
    private readonly IDisposable? _subscription;
    private readonly Task<AuthenticationState> _authenticationState;

    public PortalAuthenticationStateProvider(PersistentComponentState state, IHttpContextAccessor httpContextAccessor)
    {
        _state = state;
        var httpContext = httpContextAccessor.HttpContext;
        if (httpContext is not null)
        {
            var user = httpContext.User;
            _authenticationState = Task.FromResult(new AuthenticationState(user));
            _subscription = _state.RegisterOnPersisting(() =>
            {
                if (user.Identity?.IsAuthenticated == true)
                {
                    _state.PersistAsJson(
                        PersistenceKey,
                        user.Claims.Select(claim => new PersistedClaim(claim.Type, claim.Value)).ToList());
                }

                return Task.CompletedTask;
            });
            return;
        }

        _subscription = null;
        if (_state.TryTakeFromJson<List<PersistedClaim>>(PersistenceKey, out var claims) && claims is { Count: > 0 })
        {
            var identity = new ClaimsIdentity(
                claims.Select(claim => new Claim(claim.Type, claim.Value)),
                authenticationType: "Portal");
            _authenticationState = Task.FromResult(new AuthenticationState(new ClaimsPrincipal(identity)));
        }
        else
        {
            _authenticationState = Task.FromResult(new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity())));
        }
    }

    public override Task<AuthenticationState> GetAuthenticationStateAsync() => _authenticationState;

    public void Dispose() => _subscription?.Dispose();

    private readonly record struct PersistedClaim(string Type, string Value);
}
