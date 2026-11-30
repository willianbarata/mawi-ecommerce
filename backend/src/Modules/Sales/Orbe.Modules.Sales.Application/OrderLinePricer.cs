using Orbe.Application.Abstractions;
using Orbe.Modules.Catalog.Contracts;
using Orbe.Modules.Sales.Contracts;
using Orbe.Modules.Sales.Domain;
using Orbe.SharedKernel.Results;
using Orbe.SharedKernel.Time;

namespace Orbe.Modules.Sales.Application;

/// <summary>
/// Preço das linhas de pedidos vindos de fora do painel (loja, cardápio, mesa): itens ativos do catálogo, preço e
/// promoções do canal cotados aqui e complementos validados e precificados de novo (CA-FOOD-01/02). Nada vem do navegador.
/// </summary>
internal sealed class OrderLinePricer(ITenantContext tenant, IClock clock, ICatalogQueries catalog, IPricingService pricing)
{
    public async Task<Result<IReadOnlyList<OrderLineDraft>>> PriceAsync(IReadOnlyList<StorefrontOrderLineDraft> lines, string priceChannel, Guid? customerId, CancellationToken cancellationToken)
    {
        if (lines.Count == 0 || lines.Any(l => l.Quantity <= 0))
        {
            return SalesErrors.Empty;
        }

        var snapshots = (await catalog.GetForSaleAsync(lines.Select(l => (l.ItemId, l.VariantId)), cancellationToken))
            .DistinctBy(s => (s.ItemId, s.VariantId)).ToDictionary(s => (s.ItemId, s.VariantId));
        if (lines.Any(l => !snapshots.ContainsKey((l.ItemId, l.VariantId))))
        {
            return SalesErrors.ItemUnavailable;
        }

        var quote = await pricing.QuoteAsync(
            new PriceRequest(lines.Select(l => new PriceRequestLine(l.ItemId, l.VariantId, l.Quantity)).ToList(), priceChannel, tenant.EstablishmentId, customerId, null, clock.UtcNow),
            cancellationToken);
        var drafts = new List<OrderLineDraft>();
        for (var i = 0; i < lines.Count; i++)
        {
            var l = lines[i];
            var snap = snapshots[(l.ItemId, l.VariantId)];
            var q = i < quote.Lines.Count && quote.Lines[i].ItemId == l.ItemId && quote.Lines[i].VariantId == l.VariantId ? quote.Lines[i] : null;
            var kit = snap.KitComponents?.Select(k => new OrderKitComponent(k.ItemId, k.Quantity));
            var modifiers = await catalog.PriceModifiersAsync(l.ItemId, l.VariantId, (l.Modifiers ?? []).Select(m => new ModifierChoice(m.GroupId, m.OptionId, m.Quantity)).ToList(), cancellationToken);
            if (modifiers.IsFailure)
            {
                return modifiers.Error;
            }

            var frozen = modifiers.Value.Choices.Select(c => new OrderLineModifier(c.GroupId, c.GroupName, c.OptionId, c.OptionName, c.Quantity)).ToList();
            // OS (F10): o preço é o do orçamento aprovado, sem promoção do dia; nos demais canais o preço vem só do catálogo.
            if (priceChannel == SalesChannels.ServiceOrders && l.AgreedUnitPrice is { } agreed && agreed >= 0)
            {
                drafts.Add(new OrderLineDraft(l.ItemId, l.VariantId, snap.Name, snap.Sku, snap.Unit, snap.Ncm, snap.TrackStock, l.Quantity, decimal.Round(agreed, 2), 0m, l.Notes, kit, frozen));
                continue;
            }

            drafts.Add(new OrderLineDraft(l.ItemId, l.VariantId, q?.Name ?? snap.Name, snap.Sku, snap.Unit, snap.Ncm, snap.TrackStock, l.Quantity, (q?.UnitPrice ?? snap.Price) + modifiers.Value.Extra, q?.Discount ?? 0m, l.Notes, kit, frozen));
        }

        return drafts;
    }
}
