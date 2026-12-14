using System.Security.Cryptography;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.Extensions.Caching.Memory;

namespace MediPOS.Api.Authentication;

// One bounded process-local server store. All updates, including logout, share the same lock.
public sealed class ServerSessionTicketStore(TimeProvider clock) : ITicketStore, IDisposable
{
    private const string Privileged = "medipos.privileged_session";
    private const string Commercial = "medipos.commercial_session";
    internal const string DisplayNameProperty = "medipos.display_name";
    private static readonly object CurrentKey = new();
    private static readonly TimeSpan AbsoluteLifetime = TimeSpan.FromHours(10);
    private static readonly TimeSpan IdleLifetime = TimeSpan.FromHours(4);
    private static readonly TimeSpan OwnerLifetime = TimeSpan.FromDays(7);
    private static readonly TimeSpan OwnerIdleLifetime = TimeSpan.FromHours(12);
    private static readonly TimeSpan EmployeeLifetime = TimeSpan.FromHours(48);
    private readonly MemoryCache _tickets = new(new MemoryCacheOptions { SizeLimit = 4096 });
    private readonly object _gate = new();
    private sealed record State(AuthenticationTicket Ticket, DateTimeOffset LastActivity);

    public static void ConfigurePrivileged(AuthenticationProperties properties, DateTimeOffset now)
    {
        properties.Items[Privileged] = "1";
        // AuthenticationProperties serializes its dates at whole-second precision.
        var issued = DateTimeOffset.FromUnixTimeSeconds(now.ToUnixTimeSeconds());
        properties.IssuedUtc = issued;
        properties.ExpiresUtc = issued + AbsoluteLifetime;
    }

    public static void ConfigureCommercial(AuthenticationProperties properties, DateTimeOffset now, bool owner)
    {
        var issued = DateTimeOffset.FromUnixTimeSeconds(now.ToUnixTimeSeconds());
        properties.Items[Commercial] = owner ? "owner" : "employee";
        properties.IsPersistent = owner;
        properties.IssuedUtc = issued;
        properties.ExpiresUtc = issued + (owner ? OwnerLifetime : EmployeeLifetime);
    }

    public Task<string> StoreAsync(AuthenticationTicket ticket)
    {
        lock (_gate)
        {
            Validate(ticket);
            var key = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
            Save(key, new(Clone(ticket), ticket.Properties.IssuedUtc ?? clock.GetUtcNow()));
            if (!_tickets.TryGetValue(key, out _)) throw new InvalidOperationException("Session capacity is unavailable.");
            return Task.FromResult(key);
        }
    }

    public Task RenewAsync(string key, AuthenticationTicket ticket)
    {
        lock (_gate)
        {
            Validate(ticket);
            var original = Read(key);
            if (original is null || original.Ticket.Principal.Claims.Single().Value != ticket.Principal.Claims.Single().Value ||
                original.Ticket.Properties.IssuedUtc != ticket.Properties.IssuedUtc ||
                original.Ticket.Properties.ExpiresUtc != ticket.Properties.ExpiresUtc ||
                IsPrivileged(original.Ticket) != IsPrivileged(ticket) || CommercialKind(original.Ticket) != CommercialKind(ticket))
                throw new InvalidOperationException("A new login requires a new server session.");
            return Task.CompletedTask;
        }
    }

    public Task<AuthenticationTicket?> RetrieveAsync(string key)
    {
        lock (_gate)
            return Task.FromResult(Read(key) is { } value ? Clone(value.Ticket) : null);
    }

    public async Task<AuthenticationTicket?> RetrieveAsync(string key, HttpContext httpContext, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var ticket = await RetrieveAsync(key).ConfigureAwait(false);
        if (ticket is not null) httpContext.Items[CurrentKey] = key;
        return ticket;
    }

    public DateTimeOffset? PrivilegedExpiry(HttpContext context)
    {
        lock (_gate)
            return context.Items[CurrentKey] is string key && Read(key) is { } session && HasActivityWindow(session.Ticket)
                ? Expiry(session) : null;
    }

    public bool IsCommercialOwner(HttpContext context)
    {
        lock (_gate)
            return context.Items[CurrentKey] is string key && Read(key) is { } state && CommercialKind(state.Ticket) == "owner";
    }

    public bool RegisterActivity(HttpContext context, Guid userId)
    {
        lock (_gate)
        {
            if (context.Items[CurrentKey] is not string key || Read(key) is not { } state ||
                !HasActivityWindow(state.Ticket) || !SessionIdentity.TryGetUser(state.Ticket.Principal, out var actor) || actor != userId)
                return false;
            var now = clock.GetUtcNow();
            if (now > state.LastActivity) Save(key, state with { LastActivity = now });
            return true;
        }
    }

    public Task RemoveAsync(string key)
    {
        lock (_gate) _tickets.Remove(key);
        return Task.CompletedTask;
    }

    public void Dispose() => _tickets.Dispose();

    private void Save(string key, State state) =>
        _tickets.Set(key, state, new MemoryCacheEntryOptions { AbsoluteExpiration = Expiry(state), Size = 1 });

    private State? Read(string key)
    {
        if (_tickets.TryGetValue(key, out State? state) && state is not null && Expiry(state) > clock.GetUtcNow())
            return state;
        _tickets.Remove(key);
        return null;
    }

    private static DateTimeOffset? Expiry(State state)
    {
        var absolute = state.Ticket.Properties.ExpiresUtc;
        var idle = state.LastActivity + (CommercialKind(state.Ticket) == "owner" ? OwnerIdleLifetime : IdleLifetime);
        return HasActivityWindow(state.Ticket) && idle < absolute ? idle : absolute;
    }

    private static bool IsPrivileged(AuthenticationTicket ticket) =>
        ticket.Properties.Items.TryGetValue(Privileged, out var value) && value == "1";

    private static string? CommercialKind(AuthenticationTicket ticket) => ticket.Properties.Items.TryGetValue(Commercial, out var value) ? value : null;
    private static bool HasActivityWindow(AuthenticationTicket ticket) => IsPrivileged(ticket) || CommercialKind(ticket) == "owner";

    private void Validate(AuthenticationTicket ticket)
    {
        var now = clock.GetUtcNow();
        var lifetime = CommercialKind(ticket) switch
        {
            "owner" => OwnerLifetime,
            "employee" => EmployeeLifetime,
            _ => IsPrivileged(ticket) ? AbsoluteLifetime : (TimeSpan?)null,
        };
        if (ticket.AuthenticationScheme != GoogleAuthenticationRegistration.SessionScheme || !SessionIdentity.TryGetUser(ticket.Principal, out _) ||
            ticket.Properties.GetTokens().Any() || ticket.Properties.ExpiresUtc is not { } expires || expires <= now ||
            (lifetime is null ? expires > now.AddHours(1) :
                ticket.Properties.IssuedUtc is not { } issued || issued > now || expires != issued + lifetime.Value))
            throw new InvalidOperationException("Only a bounded internal MediPOS session can be stored.");
    }

    private static AuthenticationTicket Clone(AuthenticationTicket ticket) => new(ticket.Principal.Clone(),
        new AuthenticationProperties(new Dictionary<string, string?>(ticket.Properties.Items)), ticket.AuthenticationScheme);
}
