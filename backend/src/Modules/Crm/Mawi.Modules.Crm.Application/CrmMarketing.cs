using Mawi.Application.Abstractions;
using Mawi.Application.Events;
using Mawi.Application.Messaging;
using Mawi.Modules.Crm.Domain;
using Mawi.Modules.Customers.Contracts;
using Mawi.Modules.Sales.Contracts;
using Mawi.SharedKernel.Results;
using Mawi.SharedKernel.Time;

namespace Mawi.Modules.Crm.Application;

public sealed record CrmSegmentDto(Guid Id, string Name, SegmentFilter Filter);

public sealed record SegmentMemberDto(Guid CustomerId, string Name, string? Phone, string? Email, int Orders, decimal Total, DateTimeOffset? LastAt, string? Class);

public sealed record SegmentPreviewDto(int Count, IReadOnlyList<SegmentMemberDto> Sample);

public sealed record CampaignDto(Guid Id, string Name, Guid SegmentId, string Channel, string Message, string? CouponCode, string Status, DateTimeOffset? ScheduledAt, DateTimeOffset? SentAt,
    int Targeted, int Sent, int Excluded);

public sealed record ExclusionDto(Guid CustomerId, string Name, string Reason);

public sealed record ReasonCountDto(string Reason, int Count);

public sealed record CampaignMetricsDto(int Targeted, int Sent, int Excluded, IReadOnlyList<ReasonCountDto> Reasons, IReadOnlyList<ExclusionDto> Exclusions, int Converted, decimal Revenue, int CouponOrders);

public sealed record LoyaltyProgramDto(string Type, bool Active, decimal CashbackPercent, decimal PointsPerReal, decimal PointValue, int ExpirationDays, decimal MinimumRedeem, IReadOnlyList<Guid> ExcludedItemIds);

public sealed record LoyaltyEntryDto(Guid Id, string Kind, decimal Amount, string Description, DateTimeOffset At, DateTimeOffset? ExpiresAt, Guid? OrderId);

public sealed record LoyaltyLedgerDto(Guid CustomerId, string Type, decimal Balance, decimal MoneyValue, string Token, IReadOnlyList<LoyaltyEntryDto> Entries, IReadOnlyList<StampProgressDto> Stamps);

public sealed record StampCardDto(Guid Id, string Name, IReadOnlyList<Guid> ItemIds, int Required, string Reward, bool Active);

public sealed record PublicLoyaltyDto(string FirstName, string Type, decimal Balance, decimal MoneyValue, decimal MinimumRedeem, IReadOnlyList<StampProgressDto> Stamps);

public sealed record NpsResponseDto(Guid Id, string CustomerName, int Score, string Category, string? Comment, DateTimeOffset AnsweredAt);

public sealed record NpsDto(int Score, int Responses, int Promoters, int Passives, int Detractors, int Sent, decimal ResponseRate, IReadOnlyList<NpsResponseDto> Items);

public sealed record PublicSurveyDto(string FirstName, bool Answered);

internal static class MarketingMapping
{
    public static CrmSegmentDto ToDto(Segment s) => new(s.Id, s.Name, s.Filter);

    public static SegmentMemberDto ToMember(SegmentCandidate c) => new(c.CustomerId, c.Name, c.Phone, c.Email, c.Orders, c.Total, c.LastAt, c.Class?.ToString());

    public static CampaignDto ToDto(Campaign c) =>
        new(c.Id, c.Name, c.SegmentId, c.Channel.ToString(), c.Message, c.CouponCode, c.Status.ToString(), c.ScheduledAt, c.SentAt, c.Targeted, c.SentCount, c.ExcludedCount);

    public static LoyaltyProgramDto ToDto(LoyaltyProgram p) =>
        new(p.Type.ToString(), p.Active, p.CashbackPercent, p.PointsPerReal, p.PointValue, p.ExpirationDays, p.MinimumRedeem, p.ExcludedItemIds);

    public static StampCardDto ToDto(StampCard c) => new(c.Id, c.Name, c.ItemIds, c.Required, c.Reward, c.Active);
}

// ============================================================
// Segmentos (F11-BE-04)
// ============================================================

public sealed record ListSegmentsQuery : IQuery<IReadOnlyList<CrmSegmentDto>>;

internal sealed class ListSegmentsHandler(ICrmRepository repository) : IQueryHandler<ListSegmentsQuery, IReadOnlyList<CrmSegmentDto>>
{
    public async Task<Result<IReadOnlyList<CrmSegmentDto>>> Handle(ListSegmentsQuery r, CancellationToken cancellationToken) =>
        Result.Success<IReadOnlyList<CrmSegmentDto>>((await repository.ListSegmentsAsync(cancellationToken)).OrderBy(s => s.Name).Select(MarketingMapping.ToDto).ToList());
}

public sealed record SaveSegmentCommand(Guid? Id, string Name, SegmentFilter Filter) : ICommand<CrmSegmentDto>;

internal sealed class SaveSegmentHandler(ICrmRepository repository, ITenantContext tenant) : ICommandHandler<SaveSegmentCommand, CrmSegmentDto>
{
    public async Task<Result<CrmSegmentDto>> Handle(SaveSegmentCommand r, CancellationToken cancellationToken)
    {
        Segment segment;
        if (r.Id is { } id)
        {
            var found = (await repository.ListSegmentsAsync(cancellationToken)).FirstOrDefault(s => s.Id == id);
            if (found is null)
            {
                return CrmErrors.NotFound;
            }

            var updated = found.Update(r.Name, r.Filter ?? new SegmentFilter());
            if (updated.IsFailure)
            {
                return updated.Error;
            }

            segment = found;
        }
        else
        {
            var created = Segment.Create(tenant.RequireTenantId(), r.Name, r.Filter ?? new SegmentFilter());
            if (created.IsFailure)
            {
                return created.Error;
            }

            segment = created.Value;
            repository.Add(segment);
        }

        await repository.SaveChangesAsync(cancellationToken);
        return MarketingMapping.ToDto(segment);
    }
}

/// <summary>Contagem em tempo real do filtro (construtor de segmentos) e amostra dos primeiros clientes.</summary>
public sealed record PreviewSegmentQuery(SegmentFilter Filter, Guid? SegmentId = null) : IQuery<SegmentPreviewDto>;

internal sealed class PreviewSegmentHandler(ICrmRepository repository, SegmentAudience audience, IClock clock) : IQueryHandler<PreviewSegmentQuery, SegmentPreviewDto>
{
    public async Task<Result<SegmentPreviewDto>> Handle(PreviewSegmentQuery r, CancellationToken cancellationToken)
    {
        var filter = r.Filter;
        if (r.SegmentId is { } id)
        {
            var segment = (await repository.ListSegmentsAsync(cancellationToken)).FirstOrDefault(s => s.Id == id);
            if (segment is null)
            {
                return CrmErrors.NotFound;
            }

            filter = segment.Filter;
        }

        if (filter is null || !filter.Valid)
        {
            return CrmErrors.InvalidSegment;
        }

        var now = clock.UtcNow;
        var month = CrmTime.Local(now).Month;
        var members = (await audience.CandidatesAsync(cancellationToken)).Where(c => filter.Matches(c, now, month)).ToList();
        return new SegmentPreviewDto(members.Count, members.OrderByDescending(m => m.Total).Take(r.SegmentId is null ? 20 : 500).Select(MarketingMapping.ToMember).ToList());
    }
}

// ============================================================
// Campanhas (F11-BE-05, RN-CRM-03, CA-CRM-02)
// ============================================================

public sealed record ListCampaignsQuery : IQuery<IReadOnlyList<CampaignDto>>;

internal sealed class ListCampaignsHandler(ICrmRepository repository) : IQueryHandler<ListCampaignsQuery, IReadOnlyList<CampaignDto>>
{
    public async Task<Result<IReadOnlyList<CampaignDto>>> Handle(ListCampaignsQuery r, CancellationToken cancellationToken) =>
        Result.Success<IReadOnlyList<CampaignDto>>((await repository.ListCampaignsAsync(cancellationToken)).OrderByDescending(c => c.SentAt ?? c.ScheduledAt ?? DateTimeOffset.MaxValue).Select(MarketingMapping.ToDto).ToList());
}

public sealed record SaveCampaignCommand(Guid? Id, string Name, Guid SegmentId, string Channel, string Message, string? CouponCode) : ICommand<CampaignDto>;

internal sealed class SaveCampaignHandler(ICrmRepository repository, ITenantContext tenant) : ICommandHandler<SaveCampaignCommand, CampaignDto>
{
    public async Task<Result<CampaignDto>> Handle(SaveCampaignCommand r, CancellationToken cancellationToken)
    {
        if ((await repository.ListSegmentsAsync(cancellationToken)).All(s => s.Id != r.SegmentId))
        {
            return CrmErrors.NotFound;
        }

        if (!Enum.TryParse<CampaignChannel>(r.Channel, true, out var channel))
        {
            return CrmErrors.InvalidCampaign;
        }

        Campaign campaign;
        if (r.Id is { } id)
        {
            var found = await repository.GetCampaignAsync(id, cancellationToken);
            if (found is null)
            {
                return CrmErrors.NotFound;
            }

            var updated = found.Update(r.Name, r.SegmentId, channel, r.Message, r.CouponCode);
            if (updated.IsFailure)
            {
                return updated.Error;
            }

            campaign = found;
        }
        else
        {
            var created = Campaign.Create(tenant.RequireTenantId(), r.Name, r.SegmentId, channel, r.Message, r.CouponCode);
            if (created.IsFailure)
            {
                return created.Error;
            }

            campaign = created.Value;
            repository.Add(campaign);
        }

        await repository.SaveChangesAsync(cancellationToken);
        return MarketingMapping.ToDto(campaign);
    }
}

/// <summary>Envio da campanha: consentimento do canal, contato, limite de frequência; os excluídos ficam com o motivo.</summary>
internal sealed class CampaignSender(ICrmRepository repository, CrmDefaults defaults, SegmentAudience audience, CrmMessenger messenger, ITenantContext tenant, IClock clock)
{
    public const string NoConsentWhatsApp = "Sem consentimento para WhatsApp";
    public const string NoConsentEmail = "Sem consentimento para e-mail";

    public async Task SendAsync(Campaign campaign, CancellationToken cancellationToken)
    {
        var settings = await defaults.SettingsAsync(cancellationToken);
        var segment = (await repository.ListSegmentsAsync(cancellationToken)).First(s => s.Id == campaign.SegmentId);
        var now = clock.UtcNow;
        var month = CrmTime.Local(now).Month;
        var targets = (await audience.CandidatesAsync(cancellationToken)).Where(c => segment.Filter.Matches(c, now, month)).ToList();
        var recent = settings.MarketingIntervalDays > 0 ? await repository.ListMessagedSinceAsync(now.AddDays(-settings.MarketingIntervalDays), cancellationToken) : [];
        var whatsapp = campaign.Channel == CampaignChannel.WhatsApp;
        var sent = 0;
        var excluded = 0;
        foreach (var c in targets)
        {
            string? reason = whatsapp
                ? !c.Consents.Contains(ConsentPurposes.MarketingWhatsApp) ? NoConsentWhatsApp : c.Phone is not { Length: >= 10 } ? "Sem celular" : null
                : !c.Consents.Contains(ConsentPurposes.MarketingEmail) ? NoConsentEmail : string.IsNullOrWhiteSpace(c.Email) ? "Sem e-mail" : null;
            if (reason is null && recent.Contains(c.CustomerId))
            {
                reason = $"Recebeu outra campanha há menos de {settings.MarketingIntervalDays} dias";
            }

            if (reason is null)
            {
                var body = campaign.Render(c.Name) + (whatsapp ? "\n\nPara não receber mais, responda SAIR." : string.Empty);
                if (!await messenger.SendAsync(whatsapp ? "WhatsApp" : "Email", c.Phone, c.Email, campaign.Name, body, "crm_campaign", campaign.Id, cancellationToken))
                {
                    reason = "Falha ao enfileirar a mensagem";
                }
            }

            repository.Add(new CampaignRecipient(tenant.RequireTenantId(), campaign.Id, c.CustomerId, c.Name, reason is null ? RecipientStatus.Sent : RecipientStatus.Excluded, reason, now));
            if (reason is null)
            {
                sent++;
            }
            else
            {
                excluded++;
            }
        }

        campaign.MarkSent(targets.Count, sent, excluded, now);
        await repository.SaveChangesAsync(cancellationToken);
    }
}

/// <summary>Agenda (ou envia agora, fora do horário de silêncio) a campanha.</summary>
public sealed record ScheduleCampaignCommand(Guid Id, DateTimeOffset? At) : ICommand<CampaignDto>;

internal sealed class ScheduleCampaignHandler(ICrmRepository repository, CrmDefaults defaults, CampaignSender sender, IClock clock) : ICommandHandler<ScheduleCampaignCommand, CampaignDto>
{
    public async Task<Result<CampaignDto>> Handle(ScheduleCampaignCommand r, CancellationToken cancellationToken)
    {
        var campaign = await repository.GetCampaignAsync(r.Id, cancellationToken);
        if (campaign is null)
        {
            return CrmErrors.NotFound;
        }

        var now = clock.UtcNow;
        var settings = await defaults.SettingsAsync(cancellationToken);
        var at = r.At is { } when && when > now ? when : now;
        if (at <= now && settings.IsQuiet(CrmTime.Local(now).Hour))
        {
            // RN-CRM-03: no silêncio, a campanha "enviar agora" sai no fim do silêncio.
            var local = CrmTime.Local(now);
            var end = new DateTimeOffset(local.Date.AddHours(settings.QuietEndHour), CrmTime.Offset);
            at = (end <= local ? end.AddDays(1) : end).ToUniversalTime();
        }

        var scheduled = campaign.Schedule(at);
        if (scheduled.IsFailure)
        {
            return scheduled.Error;
        }

        if (at <= now)
        {
            await sender.SendAsync(campaign, cancellationToken);
        }
        else
        {
            await repository.SaveChangesAsync(cancellationToken);
        }

        return MarketingMapping.ToDto(campaign);
    }
}

public sealed record CancelCampaignCommand(Guid Id) : ICommand<CampaignDto>;

internal sealed class CancelCampaignHandler(ICrmRepository repository) : ICommandHandler<CancelCampaignCommand, CampaignDto>
{
    public async Task<Result<CampaignDto>> Handle(CancelCampaignCommand r, CancellationToken cancellationToken)
    {
        var campaign = await repository.GetCampaignAsync(r.Id, cancellationToken);
        if (campaign is null)
        {
            return CrmErrors.NotFound;
        }

        var canceled = campaign.Cancel();
        if (canceled.IsFailure)
        {
            return canceled.Error;
        }

        await repository.SaveChangesAsync(cancellationToken);
        return MarketingMapping.ToDto(campaign);
    }
}

/// <summary>Job: envia as campanhas agendadas que venceram (fora do horário de silêncio).</summary>
public sealed record DispatchCampaignsCommand : ICommand<int>;

internal sealed class DispatchCampaignsHandler(ICrmRepository repository, CrmDefaults defaults, CampaignSender sender, IClock clock) : ICommandHandler<DispatchCampaignsCommand, int>
{
    public async Task<Result<int>> Handle(DispatchCampaignsCommand r, CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var settings = await defaults.SettingsAsync(cancellationToken);
        if (settings.IsQuiet(CrmTime.Local(now).Hour))
        {
            return 0;
        }

        var due = (await repository.ListCampaignsAsync(cancellationToken)).Where(c => c.Status == CampaignStatus.Scheduled && c.ScheduledAt <= now).ToList();
        foreach (var campaign in due)
        {
            await sender.SendAsync(campaign, cancellationToken);
        }

        return due.Count;
    }
}

/// <summary>Métricas: enviados, excluídos com motivo, convertidos e receita atribuída na janela (compras pagas após o envio).</summary>
public sealed record GetCampaignMetricsQuery(Guid Id) : IQuery<CampaignMetricsDto>;

internal sealed class GetCampaignMetricsHandler(ICrmRepository repository, CrmDefaults defaults, ISalesCrmService sales) : IQueryHandler<GetCampaignMetricsQuery, CampaignMetricsDto>
{
    public async Task<Result<CampaignMetricsDto>> Handle(GetCampaignMetricsQuery r, CancellationToken cancellationToken)
    {
        var campaign = await repository.GetCampaignAsync(r.Id, cancellationToken);
        if (campaign is null)
        {
            return CrmErrors.NotFound;
        }

        var recipients = await repository.ListRecipientsAsync(campaign.Id, null, cancellationToken);
        var excluded = recipients.Where(x => x.Status == RecipientStatus.Excluded).ToList();
        var sentIds = recipients.Where(x => x.Status == RecipientStatus.Sent).Select(x => x.CustomerId).ToList();
        var converted = 0;
        var revenue = 0m;
        var couponOrders = 0;
        if (campaign.SentAt is { } sentAt && sentIds.Count > 0)
        {
            var settings = await defaults.SettingsAsync(cancellationToken);
            var until = sentAt.AddDays(settings.AttributionDays);
            var purchases = (await sales.GetPurchasesAsync(sentIds, sentAt, 50_000, cancellationToken)).Where(p => p.At <= until).ToList();
            converted = purchases.Select(p => p.CustomerId).Distinct().Count();
            revenue = purchases.Sum(p => p.Total);
            couponOrders = campaign.CouponCode is { } code ? purchases.Count(p => string.Equals(p.CouponCode, code, StringComparison.OrdinalIgnoreCase)) : 0;
        }

        return new CampaignMetricsDto(campaign.Targeted, campaign.SentCount, campaign.ExcludedCount,
            excluded.GroupBy(x => x.Reason ?? string.Empty).Select(g => new ReasonCountDto(g.Key, g.Count())).OrderByDescending(x => x.Count).ToList(),
            excluded.OrderBy(x => x.CustomerName).Select(x => new ExclusionDto(x.CustomerId, x.CustomerName, x.Reason ?? string.Empty)).ToList(),
            converted, revenue, couponOrders);
    }
}

// ============================================================
// Fidelidade (F11-BE-06, RN-CRM-04, CA-CRM-03)
// ============================================================

public sealed record GetLoyaltyProgramQuery : IQuery<LoyaltyProgramDto>;

internal sealed class GetLoyaltyProgramHandler(CrmDefaults defaults, ICrmRepository repository) : IQueryHandler<GetLoyaltyProgramQuery, LoyaltyProgramDto>
{
    public async Task<Result<LoyaltyProgramDto>> Handle(GetLoyaltyProgramQuery r, CancellationToken cancellationToken)
    {
        var p = await defaults.LoyaltyAsync(cancellationToken);
        await repository.SaveChangesAsync(cancellationToken);
        return MarketingMapping.ToDto(p);
    }
}

public sealed record UpdateLoyaltyProgramCommand(string Type, bool Active, decimal CashbackPercent, decimal PointsPerReal, decimal PointValue, int ExpirationDays, decimal MinimumRedeem, IReadOnlyList<Guid>? ExcludedItemIds)
    : ICommand<LoyaltyProgramDto>;

internal sealed class UpdateLoyaltyProgramHandler(CrmDefaults defaults, ICrmRepository repository) : ICommandHandler<UpdateLoyaltyProgramCommand, LoyaltyProgramDto>
{
    public async Task<Result<LoyaltyProgramDto>> Handle(UpdateLoyaltyProgramCommand r, CancellationToken cancellationToken)
    {
        if (!Enum.TryParse<LoyaltyType>(r.Type, true, out var type))
        {
            return CrmErrors.InvalidLoyalty;
        }

        var p = await defaults.LoyaltyAsync(cancellationToken);
        var updated = p.Update(type, r.Active, r.CashbackPercent, r.PointsPerReal, r.PointValue, r.ExpirationDays, r.MinimumRedeem, r.ExcludedItemIds ?? []);
        if (updated.IsFailure)
        {
            return updated.Error;
        }

        await repository.SaveChangesAsync(cancellationToken);
        return MarketingMapping.ToDto(p);
    }
}

/// <summary>Conta de fidelidade do cliente (criada no primeiro crédito, com o link público).</summary>
internal sealed class LoyaltyAccounts(ICrmRepository repository, ITenantContext tenant)
{
    public async Task<LoyaltyAccount> EnsureAsync(Guid customerId, CancellationToken cancellationToken)
    {
        var account = await repository.GetAccountAsync(customerId, cancellationToken);
        if (account is null)
        {
            account = LoyaltyAccount.Create(tenant.RequireTenantId(), customerId);
            repository.Add(account);
        }

        return account;
    }
}

public sealed record GetLoyaltyLedgerQuery(Guid CustomerId) : IQuery<LoyaltyLedgerDto>;

internal sealed class GetLoyaltyLedgerHandler(ICrmRepository repository, CrmDefaults defaults, LoyaltyAccounts accounts, ICustomerQueries customers) : IQueryHandler<GetLoyaltyLedgerQuery, LoyaltyLedgerDto>
{
    public async Task<Result<LoyaltyLedgerDto>> Handle(GetLoyaltyLedgerQuery r, CancellationToken cancellationToken)
    {
        if (await customers.GetAsync(r.CustomerId, cancellationToken) is null)
        {
            return CrmErrors.NotFound;
        }

        var program = await defaults.LoyaltyAsync(cancellationToken);
        var account = await accounts.EnsureAsync(r.CustomerId, cancellationToken);
        var entries = await repository.ListEntriesAsync(r.CustomerId, null, cancellationToken);
        var stamps = GetCustomer360Handler.StampProgress(await repository.ListStampCardsAsync(cancellationToken), await repository.ListStampEntriesAsync(r.CustomerId, null, cancellationToken));
        await repository.SaveChangesAsync(cancellationToken);
        var balance = entries.Sum(e => e.Amount);
        return new LoyaltyLedgerDto(r.CustomerId, program.Type.ToString(), balance, program.MoneyValue(balance), account.Token,
            entries.OrderByDescending(e => e.At).Select(e => new LoyaltyEntryDto(e.Id, e.Kind.ToString(), e.Amount, e.Description, e.At, e.ExpiresAt, e.OrderId)).ToList(), stamps);
    }
}

/// <summary>Resgate: debita o saldo e vira crédito na loja (usado como forma de pagamento nas vendas).</summary>
public sealed record RedeemLoyaltyCommand(Guid CustomerId, decimal Amount) : ICommand<LoyaltyLedgerDto>;

internal sealed class RedeemLoyaltyHandler(ICrmRepository repository, CrmDefaults defaults, ISalesCrmService sales, ICustomerQueries customers, ITenantContext tenant, IClock clock, IDispatcher dispatcher)
    : ICommandHandler<RedeemLoyaltyCommand, LoyaltyLedgerDto>
{
    public async Task<Result<LoyaltyLedgerDto>> Handle(RedeemLoyaltyCommand r, CancellationToken cancellationToken)
    {
        if (await customers.GetAsync(r.CustomerId, cancellationToken) is null)
        {
            return CrmErrors.NotFound;
        }

        var program = await defaults.LoyaltyAsync(cancellationToken);
        if (!program.Active)
        {
            return CrmErrors.LoyaltyInactive;
        }

        var balance = (await repository.ListEntriesAsync(r.CustomerId, null, cancellationToken)).Sum(e => e.Amount);
        if (r.Amount <= 0 || r.Amount > balance || r.Amount < program.MinimumRedeem)
        {
            return CrmErrors.RedeemTooLow;
        }

        var entry = new LoyaltyEntry(tenant.RequireTenantId(), r.CustomerId, LoyaltyEntryKind.Redeem, -r.Amount, $"Resgate como crédito na loja ({program.MoneyValue(r.Amount):C})", clock.UtcNow);
        var granted = await sales.GrantStoreCreditAsync(r.CustomerId, program.MoneyValue(r.Amount), entry.Id, program.Type == LoyaltyType.Cashback ? "Resgate de cashback" : "Resgate de pontos", cancellationToken);
        if (granted.IsFailure)
        {
            return granted.Error;
        }

        repository.Add(entry);
        await repository.SaveChangesAsync(cancellationToken);
        return await dispatcher.Send(new GetLoyaltyLedgerQuery(r.CustomerId), cancellationToken);
    }
}

public sealed record AdjustLoyaltyCommand(Guid CustomerId, decimal Amount, string Description) : ICommand<LoyaltyLedgerDto>;

internal sealed class AdjustLoyaltyHandler(ICrmRepository repository, LoyaltyAccounts accounts, ICustomerQueries customers, ITenantContext tenant, IClock clock, IDispatcher dispatcher) : ICommandHandler<AdjustLoyaltyCommand, LoyaltyLedgerDto>
{
    public async Task<Result<LoyaltyLedgerDto>> Handle(AdjustLoyaltyCommand r, CancellationToken cancellationToken)
    {
        if (await customers.GetAsync(r.CustomerId, cancellationToken) is null)
        {
            return CrmErrors.NotFound;
        }

        if (r.Amount == 0 || string.IsNullOrWhiteSpace(r.Description))
        {
            return CrmErrors.InvalidLoyalty;
        }

        await accounts.EnsureAsync(r.CustomerId, cancellationToken);
        repository.Add(new LoyaltyEntry(tenant.RequireTenantId(), r.CustomerId, LoyaltyEntryKind.Adjust, decimal.Round(r.Amount, 2), r.Description.Trim(), clock.UtcNow));
        await repository.SaveChangesAsync(cancellationToken);
        return await dispatcher.Send(new GetLoyaltyLedgerQuery(r.CustomerId), cancellationToken);
    }
}

/// <summary>Job: vence o saldo antigo (créditos mais velhos são consumidos primeiro).</summary>
public sealed record ExpireLoyaltyCommand : ICommand<int>;

internal sealed class ExpireLoyaltyHandler(ICrmRepository repository, ITenantContext tenant, IClock clock) : ICommandHandler<ExpireLoyaltyCommand, int>
{
    public async Task<Result<int>> Handle(ExpireLoyaltyCommand r, CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var expired = 0;
        foreach (var customerId in await repository.ListCustomersWithExpiredCreditsAsync(now, cancellationToken))
        {
            var amount = LoyaltyMath.ToExpire(await repository.ListEntriesAsync(customerId, null, cancellationToken), now);
            if (amount > 0)
            {
                repository.Add(new LoyaltyEntry(tenant.RequireTenantId(), customerId, LoyaltyEntryKind.Expire, -amount, "Saldo vencido", now));
                expired++;
            }
        }

        await repository.SaveChangesAsync(cancellationToken);
        return expired;
    }
}

public sealed record GetPublicLoyaltyQuery(string Token) : IQuery<PublicLoyaltyDto>;

internal sealed class GetPublicLoyaltyHandler(ICrmRepository repository, ICustomerQueries customers) : IQueryHandler<GetPublicLoyaltyQuery, PublicLoyaltyDto>
{
    public async Task<Result<PublicLoyaltyDto>> Handle(GetPublicLoyaltyQuery r, CancellationToken cancellationToken)
    {
        var account = string.IsNullOrWhiteSpace(r.Token) || r.Token.Length != 32 ? null : await repository.GetAccountByTokenAsync(r.Token.ToLowerInvariant(), cancellationToken);
        var customer = account is null ? null : await customers.GetAsync(account.CustomerId, cancellationToken);
        if (account is null || customer is null)
        {
            return CrmErrors.NotFound;
        }

        var program = await repository.GetLoyaltyProgramAsync(cancellationToken);
        var balance = (await repository.ListEntriesAsync(account.CustomerId, null, cancellationToken)).Sum(e => e.Amount);
        var stamps = GetCustomer360Handler.StampProgress(await repository.ListStampCardsAsync(cancellationToken), await repository.ListStampEntriesAsync(account.CustomerId, null, cancellationToken));
        return new PublicLoyaltyDto(CrmTime.FirstName(customer.Name), (program?.Type ?? LoyaltyType.Cashback).ToString(), balance, program?.MoneyValue(balance) ?? balance, program?.MinimumRedeem ?? 0, stamps);
    }
}

// ============================================================
// Cartão de selos (F11-BE-06)
// ============================================================

public sealed record ListStampCardsQuery : IQuery<IReadOnlyList<StampCardDto>>;

internal sealed class ListStampCardsHandler(ICrmRepository repository) : IQueryHandler<ListStampCardsQuery, IReadOnlyList<StampCardDto>>
{
    public async Task<Result<IReadOnlyList<StampCardDto>>> Handle(ListStampCardsQuery r, CancellationToken cancellationToken) =>
        Result.Success<IReadOnlyList<StampCardDto>>((await repository.ListStampCardsAsync(cancellationToken)).OrderBy(c => c.Name).Select(MarketingMapping.ToDto).ToList());
}

public sealed record SaveStampCardCommand(Guid? Id, string Name, IReadOnlyList<Guid> ItemIds, int Required, string Reward, bool Active = true) : ICommand<StampCardDto>;

internal sealed class SaveStampCardHandler(ICrmRepository repository, ITenantContext tenant) : ICommandHandler<SaveStampCardCommand, StampCardDto>
{
    public async Task<Result<StampCardDto>> Handle(SaveStampCardCommand r, CancellationToken cancellationToken)
    {
        StampCard card;
        if (r.Id is { } id)
        {
            var found = (await repository.ListStampCardsAsync(cancellationToken)).FirstOrDefault(c => c.Id == id);
            if (found is null)
            {
                return CrmErrors.NotFound;
            }

            var updated = found.Update(r.Name, r.ItemIds ?? [], r.Required, r.Reward, r.Active);
            if (updated.IsFailure)
            {
                return updated.Error;
            }

            card = found;
        }
        else
        {
            var created = StampCard.Create(tenant.RequireTenantId(), r.Name, r.ItemIds ?? [], r.Required, r.Reward);
            if (created.IsFailure)
            {
                return created.Error;
            }

            card = created.Value;
            repository.Add(card);
        }

        await repository.SaveChangesAsync(cancellationToken);
        return MarketingMapping.ToDto(card);
    }
}

public sealed record RedeemStampRewardCommand(Guid CardId, Guid CustomerId) : ICommand<LoyaltyLedgerDto>;

internal sealed class RedeemStampRewardHandler(ICrmRepository repository, ITenantContext tenant, IClock clock, IDispatcher dispatcher) : ICommandHandler<RedeemStampRewardCommand, LoyaltyLedgerDto>
{
    public async Task<Result<LoyaltyLedgerDto>> Handle(RedeemStampRewardCommand r, CancellationToken cancellationToken)
    {
        var card = (await repository.ListStampCardsAsync(cancellationToken)).FirstOrDefault(c => c.Id == r.CardId);
        if (card is null)
        {
            return CrmErrors.NotFound;
        }

        var total = (await repository.ListStampEntriesAsync(r.CustomerId, null, cancellationToken)).Where(e => e.CardId == card.Id).Sum(e => e.Stamps);
        if (total < card.Required)
        {
            return CrmErrors.NoReward;
        }

        repository.Add(new StampEntry(tenant.RequireTenantId(), card.Id, r.CustomerId, -card.Required, $"Recompensa usada: {card.Reward}", clock.UtcNow, null));
        await repository.SaveChangesAsync(cancellationToken);
        return await dispatcher.Send(new GetLoyaltyLedgerQuery(r.CustomerId), cancellationToken);
    }
}

// ============================================================
// Eventos de vendas: fidelidade, selos, indicadores e NPS
// ============================================================

/// <summary>Pedido pago: cashback/pontos (RN-CRM-04: só pago), selos e indicadores do cliente. Idempotente por pedido.</summary>
internal sealed class CrmOrderPaidHandler(ICrmRepository repository, ISalesCrmService sales, LoyaltyAccounts accounts, CustomerMetrics metrics, ITenantContext tenant, IClock clock)
    : IIntegrationEventHandler<OrderPaidIntegrationEvent>
{
    public async Task Handle(OrderPaidIntegrationEvent e, CancellationToken cancellationToken)
    {
        var purchase = await sales.GetPaidPurchaseAsync(e.OrderId, cancellationToken);
        if (purchase is null)
        {
            return;
        }

        var now = clock.UtcNow;
        var program = await repository.GetLoyaltyProgramAsync(cancellationToken);
        if (program is { Active: true } && (await repository.ListEntriesAsync(null, e.OrderId, cancellationToken)).All(x => x.Kind != LoyaltyEntryKind.Earn))
        {
            var earn = program.EarnFor(purchase.Total, purchase.Lines.Select(l => (l.ItemId, l.Total)));
            if (earn > 0)
            {
                await accounts.EnsureAsync(purchase.CustomerId, cancellationToken);
                var what = program.Type == LoyaltyType.Cashback ? $"Cashback de {program.CashbackPercent:0.##}%" : $"{earn:0} pontos";
                repository.Add(new LoyaltyEntry(tenant.RequireTenantId(), purchase.CustomerId, LoyaltyEntryKind.Earn, earn, $"{what} — pedido {purchase.Number}", now, e.OrderId, null,
                    program.ExpirationDays > 0 ? now.AddDays(program.ExpirationDays) : null));
            }
        }

        var stamped = (await repository.ListStampEntriesAsync(null, e.OrderId, cancellationToken)).Select(x => x.CardId).ToHashSet();
        foreach (var card in (await repository.ListStampCardsAsync(cancellationToken)).Where(c => c.Active && !stamped.Contains(c.Id)))
        {
            var stamps = card.StampsFor(purchase.Lines.Select(l => (l.ItemId, l.Quantity)));
            if (stamps > 0)
            {
                repository.Add(new StampEntry(tenant.RequireTenantId(), card.Id, purchase.CustomerId, stamps, $"{stamps} selo(s) — pedido {purchase.Number}", now, e.OrderId));
            }
        }

        await repository.SaveChangesAsync(cancellationToken);
        await metrics.RefreshAsync([purchase.CustomerId], cancellationToken);
    }
}

/// <summary>Devolução: estorna o cashback/pontos proporcional (CA-CRM-03); uma vez por devolução.</summary>
internal sealed class CrmOrderReturnedHandler(ICrmRepository repository, ITenantContext tenant, IClock clock) : IIntegrationEventHandler<OrderReturnedIntegrationEvent>
{
    public async Task Handle(OrderReturnedIntegrationEvent e, CancellationToken cancellationToken)
    {
        var entries = await repository.ListEntriesAsync(null, e.OrderId, cancellationToken);
        if (entries.Count == 0 || entries.Any(x => x.ReferenceId == e.ReturnId))
        {
            return;
        }

        var earned = entries.Where(x => x.Kind == LoyaltyEntryKind.Earn).Sum(x => x.Amount);
        var reversed = -entries.Where(x => x.Kind == LoyaltyEntryKind.Reverse).Sum(x => x.Amount);
        var amount = LoyaltyMath.Reversal(earned, reversed, e.Amount, e.OrderTotal);
        if (amount <= 0)
        {
            return;
        }

        var customerId = entries.First().CustomerId;
        repository.Add(new LoyaltyEntry(tenant.RequireTenantId(), customerId, LoyaltyEntryKind.Reverse, -amount, $"Estorno por devolução de {e.Amount:C}", clock.UtcNow, e.OrderId, e.ReturnId));
        await repository.SaveChangesAsync(cancellationToken);
    }
}

/// <summary>Pedido concluído: agenda o NPS (X horas depois), respeitando o intervalo mínimo por cliente.</summary>
internal sealed class CrmOrderCompletedHandler(ICrmRepository repository, CrmDefaults defaults, ICustomerQueries customers, ITenantContext tenant, IClock clock) : IIntegrationEventHandler<OrderCompletedIntegrationEvent>
{
    public async Task Handle(OrderCompletedIntegrationEvent e, CancellationToken cancellationToken)
    {
        if (e.CustomerId is not { } customerId)
        {
            return;
        }

        var settings = await defaults.SettingsAsync(cancellationToken);
        var now = clock.UtcNow;
        var previous = await repository.ListSurveysAsync(null, null, customerId, null, cancellationToken);
        if (!settings.SurveyEnabled || previous.Any(s => s.OrderId == e.OrderId) || previous.Any(s => s.SendAt > now.AddDays(-settings.SurveyCooldownDays)))
        {
            await repository.SaveChangesAsync(cancellationToken);
            return;
        }

        var customer = await customers.GetAsync(customerId, cancellationToken);
        if (customer?.Phone is not { Length: >= 10 })
        {
            await repository.SaveChangesAsync(cancellationToken);
            return;
        }

        repository.Add(Survey.Create(tenant.RequireTenantId(), customerId, customer.Name, customer.Phone, e.OrderId, "Order", now.AddHours(settings.SurveyDelayHours)));
        await repository.SaveChangesAsync(cancellationToken);
    }
}

// ============================================================
// NPS (F11-BE-07, F11-FE-06)
// ============================================================

/// <summary>Job: envia as pesquisas que chegaram na hora, com o link público de resposta.</summary>
public sealed record DispatchSurveysCommand : ICommand<int>;

internal sealed class DispatchSurveysHandler(ICrmRepository repository, CrmMessenger messenger, IClock clock) : ICommandHandler<DispatchSurveysCommand, int>
{
    public async Task<Result<int>> Handle(DispatchSurveysCommand r, CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var due = await repository.ListDueSurveysAsync(now, 500, cancellationToken);
        var baseUrl = await messenger.BaseUrlAsync(cancellationToken) ?? string.Empty;
        foreach (var survey in due)
        {
            await messenger.SendAsync("WhatsApp", survey.Phone, null, null,
                $"Olá, {CrmTime.FirstName(survey.CustomerName)}! De 0 a 10, quanto você nos recomendaria a um amigo? Responda em 10 segundos: {baseUrl}/nps/{survey.Token}",
                "crm_survey", survey.Id, cancellationToken);
            survey.MarkSent(now);
        }

        await repository.SaveChangesAsync(cancellationToken);
        return due.Count;
    }
}

public sealed record SurveyLinkDto(Guid Id, string Token, DateTimeOffset SendAt);

/// <summary>Pesquisa enviada na hora para um cliente (botão "Enviar NPS" na ficha).</summary>
public sealed record SendSurveyCommand(Guid CustomerId) : ICommand<SurveyLinkDto>;

internal sealed class SendSurveyHandler(ICrmRepository repository, ICustomerQueries customers, ITenantContext tenant, IClock clock, IDispatcher dispatcher) : ICommandHandler<SendSurveyCommand, SurveyLinkDto>
{
    public async Task<Result<SurveyLinkDto>> Handle(SendSurveyCommand r, CancellationToken cancellationToken)
    {
        var customer = await customers.GetAsync(r.CustomerId, cancellationToken);
        if (customer is null)
        {
            return CrmErrors.NotFound;
        }

        if (customer.Phone is not { Length: >= 10 })
        {
            return Error.Validation("crm.phone_required", "O cliente precisa de celular para receber a pesquisa.");
        }

        var survey = Survey.Create(tenant.RequireTenantId(), customer.Id, customer.Name, customer.Phone, null, "Manual", clock.UtcNow);
        repository.Add(survey);
        await repository.SaveChangesAsync(cancellationToken);
        await dispatcher.Send(new DispatchSurveysCommand(), cancellationToken);
        return new SurveyLinkDto(survey.Id, survey.Token, survey.SendAt);
    }
}

public sealed record GetNpsQuery(DateOnly From, DateOnly To) : IQuery<NpsDto>;

internal sealed class GetNpsHandler(ICrmRepository repository) : IQueryHandler<GetNpsQuery, NpsDto>
{
    public async Task<Result<NpsDto>> Handle(GetNpsQuery r, CancellationToken cancellationToken)
    {
        if (r.To < r.From || r.To.DayNumber - r.From.DayNumber > 366)
        {
            return CrmErrors.InvalidSurvey;
        }

        var from = new DateTimeOffset(r.From.ToDateTime(TimeOnly.MinValue), CrmTime.Offset).ToUniversalTime();
        var to = new DateTimeOffset(r.To.AddDays(1).ToDateTime(TimeOnly.MinValue), CrmTime.Offset).ToUniversalTime();
        var surveys = await repository.ListSurveysAsync(from, to, null, null, cancellationToken);
        var answered = surveys.Where(s => s.Score is not null).ToList();
        var promoters = answered.Count(s => s.Score >= 9);
        var detractors = answered.Count(s => s.Score <= 6);
        var sent = surveys.Count(s => s.SentAt is not null);
        var score = answered.Count == 0 ? 0 : (int)Math.Round((promoters - detractors) * 100.0 / answered.Count);
        return new NpsDto(score, answered.Count, promoters, answered.Count - promoters - detractors, detractors, sent, sent == 0 ? 0 : Math.Round(answered.Count * 100m / sent, 1),
            answered.OrderByDescending(s => s.AnsweredAt).Take(200).Select(s => new NpsResponseDto(s.Id, s.CustomerName, s.Score!.Value, Survey.Category(s.Score.Value), s.Comment, s.AnsweredAt!.Value)).ToList());
    }
}

public sealed record GetPublicSurveyQuery(string Token) : IQuery<PublicSurveyDto>;

internal sealed class GetPublicSurveyHandler(ICrmRepository repository) : IQueryHandler<GetPublicSurveyQuery, PublicSurveyDto>
{
    public async Task<Result<PublicSurveyDto>> Handle(GetPublicSurveyQuery r, CancellationToken cancellationToken)
    {
        var survey = string.IsNullOrWhiteSpace(r.Token) || r.Token.Length != 32 ? null : await repository.GetSurveyByTokenAsync(r.Token.ToLowerInvariant(), cancellationToken);
        return survey is null ? CrmErrors.NotFound : new PublicSurveyDto(CrmTime.FirstName(survey.CustomerName), survey.AnsweredAt is not null);
    }
}

public sealed record AnswerPublicSurveyCommand(string Token, int Score, string? Comment) : ICommand;

internal sealed class AnswerPublicSurveyHandler(ICrmRepository repository, IClock clock) : ICommandHandler<AnswerPublicSurveyCommand>
{
    public async Task<Result> Handle(AnswerPublicSurveyCommand r, CancellationToken cancellationToken)
    {
        var survey = string.IsNullOrWhiteSpace(r.Token) || r.Token.Length != 32 ? null : await repository.GetSurveyByTokenAsync(r.Token.ToLowerInvariant(), cancellationToken);
        if (survey is null)
        {
            return CrmErrors.NotFound;
        }

        var answered = survey.Answer(r.Score, r.Comment, clock.UtcNow);
        if (answered.IsFailure)
        {
            return answered.Error;
        }

        await repository.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
