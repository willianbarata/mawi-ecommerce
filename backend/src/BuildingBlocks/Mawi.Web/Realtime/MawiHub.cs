using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Mawi.Application.Abstractions;
using Mawi.Web.Auth;

namespace Mawi.Web.Realtime;

/// <summary>
/// Hub base: toda conexão autenticada entra nos grupos do seu tenant/unidade
/// (docs/10-arquitetura.md §10). Canais: orders, kitchen, pos, print.
/// </summary>
[Authorize]
public sealed class MawiHub : Hub
{
    public static string TenantGroup(Guid tenantId, string channel) => $"tenant:{tenantId}:{channel}";

    public static string EstablishmentGroup(Guid tenantId, Guid establishmentId, string channel) =>
        $"tenant:{tenantId}:establishment:{establishmentId}:{channel}";

    /// <summary>O cliente pede para assinar um canal; o tenant vem sempre do token.</summary>
    public async Task Subscribe(string channel, Guid? establishmentId = null)
    {
        if (!Guid.TryParse(Context.User?.FindFirst(MawiClaims.TenantId)?.Value, out var tenantId))
        {
            throw new HubException("Conexão sem tenant.");
        }

        if (string.IsNullOrWhiteSpace(channel) || channel.Length > 40)
        {
            throw new HubException("Canal inválido.");
        }

        var group = establishmentId.HasValue
            ? EstablishmentGroup(tenantId, establishmentId.Value, channel)
            : TenantGroup(tenantId, channel);
        await Groups.AddToGroupAsync(Context.ConnectionId, group);
    }
}

public sealed class SignalRNotifier(IHubContext<MawiHub> hub) : IRealtimeNotifier
{
    public Task SendToTenantAsync(Guid tenantId, string channel, string method, object payload, CancellationToken cancellationToken = default) =>
        hub.Clients.Group(MawiHub.TenantGroup(tenantId, channel)).SendAsync(method, payload, cancellationToken);

    public Task SendToEstablishmentAsync(Guid tenantId, Guid establishmentId, string channel, string method, object payload, CancellationToken cancellationToken = default) =>
        hub.Clients.Group(MawiHub.EstablishmentGroup(tenantId, establishmentId, channel)).SendAsync(method, payload, cancellationToken);
}
