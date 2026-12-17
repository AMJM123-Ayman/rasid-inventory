using Microsoft.AspNetCore.SignalR;
using Rasid.Application.Stock;
using Rasid.Web.Infrastructure;

namespace Rasid.Web.Realtime;

/// <summary>
/// Pushes alerts to open pages. It sits outside <c>/api</c>, so it signs in with the screens' cookie, and every
/// connection joins only its own company's group: the company comes from the cookie, never from the client.
/// </summary>
public sealed class AlertsHub : Hub
{
    public const string Path = "/hubs/alerts";
    public const string LowStockMethod = "lowStock";

    public static string GroupOf(Guid tenantId) => $"tenant:{tenantId:N}";

    public override async Task OnConnectedAsync()
    {
        if (!Guid.TryParse(Context.User?.FindFirst(HttpCurrentTenant.TenantClaim)?.Value, out var tenantId) || tenantId == Guid.Empty)
        {
            Context.Abort();
            return;
        }

        await Groups.AddToGroupAsync(Context.ConnectionId, GroupOf(tenantId));
        await base.OnConnectedAsync();
    }
}

public sealed class HubLowStockNotifier(IHubContext<AlertsHub> hub) : ILowStockNotifier
{
    public Task SendAsync(Guid tenantId, IReadOnlyList<LowStockAlert> alerts, CancellationToken ct) =>
        hub.Clients.Group(AlertsHub.GroupOf(tenantId)).SendAsync(AlertsHub.LowStockMethod, alerts, ct);
}
