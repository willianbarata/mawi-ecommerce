using System.Globalization;
using System.IO.Compression;
using System.Text;
using Mawi.Application.Abstractions;
using Mawi.Application.Events;
using Mawi.Application.Messaging;
using Mawi.Application.Pagination;
using Mawi.Modules.Catalog.Contracts;
using Mawi.Modules.Customers.Contracts;
using Mawi.Modules.Fiscal.Contracts;
using Mawi.Modules.Fiscal.Domain;
using Mawi.Modules.Notifications.Contracts;
using Mawi.Modules.Organization.Contracts;
using Mawi.Modules.Sales.Contracts;
using Mawi.SharedKernel.Results;
using Mawi.SharedKernel.Time;

namespace Mawi.Modules.Fiscal.Application;

// ============================================================
// Portas
// ============================================================

public sealed record FiscalDocumentFilter(string? Type, string? Status, DateTimeOffset? From, DateTimeOffset? To, string? Q, Guid? OrderId);

public interface IFiscalRepository
{
    Task<FiscalConfig?> GetConfigAsync(Guid establishmentKey, CancellationToken cancellationToken);

    /// <summary>Configuração travada (SELECT ... FOR UPDATE) para reservar numeração; cria a padrão se faltar.</summary>
    Task<FiscalConfig> LockConfigAsync(Guid establishmentKey, CancellationToken cancellationToken);

    Task<IReadOnlyList<TaxRule>> ListRulesAsync(CancellationToken cancellationToken);

    Task<TaxRule?> GetRuleAsync(Guid id, CancellationToken cancellationToken);

    Task<FiscalDocument?> GetDocumentAsync(Guid id, CancellationToken cancellationToken);

    Task<IReadOnlyList<FiscalDocument>> ListByOrderAsync(Guid orderId, CancellationToken cancellationToken);

    Task<PagedResult<FiscalDocument>> SearchAsync(FiscalDocumentFilter filter, PageRequest page, CancellationToken cancellationToken);

    Task<IReadOnlyList<FiscalDocument>> ListBetweenAsync(DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken cancellationToken);

    Task<IReadOnlyList<FiscalDocument>> ListContingencyAsync(CancellationToken cancellationToken);

    Task<bool> HasAuthorizedAsync(FiscalEnvironment environment, CancellationToken cancellationToken);

    Task<bool> NumbersUsedAsync(FiscalDocumentType type, int series, long from, long to, CancellationToken cancellationToken);

    Task<IReadOnlyList<NumberDisablement>> ListDisablementsAsync(CancellationToken cancellationToken);

    void Add<T>(T entity)
        where T : class;

    void Remove<T>(T entity)
        where T : class;

    Task<Result<T>> InTransactionAsync<T>(Func<Task<Result<T>>> work, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}

public sealed record FiscalIssuer(string Name, string Document, string? AddressLine, string State, string? StateRegistration, string? MunicipalRegistration, string? MunicipalServiceCode, TaxRegime Regime);

public sealed record FiscalSubmission(FiscalDocument Document, FiscalIssuer Issuer, bool SefazOutage);

public enum ProviderOutcome
{
    Authorized,
    Rejected,
    Contingency,
}

public sealed record FiscalProviderResult(ProviderOutcome Outcome, string? Protocol, string? Code, string? Message, string? Xml);

/// <summary>
/// Porta do emissor fiscal (docs/20 §20.9 — anti-corrupção). Nesta fase só existe o provedor SIMULADO de
/// homologação: nada é enviado à SEFAZ nem a provedores comerciais.
/// </summary>
public interface IFiscalProvider
{
    string Code { get; }

    bool SupportsProduction { get; }

    Task<FiscalProviderResult> SendAsync(FiscalSubmission submission, CancellationToken cancellationToken);

    Task<FiscalProviderResult> CancelAsync(FiscalDocument document, string reason, CancellationToken cancellationToken);

    Task<FiscalProviderResult> CorrectAsync(FiscalDocument document, string text, int sequence, CancellationToken cancellationToken);

    Task<FiscalProviderResult> DisableAsync(FiscalDocumentType type, int series, long from, long to, string reason, CancellationToken cancellationToken);
}

// ============================================================
// Rejeições traduzidas com ação sugerida (F6-BE-06 / RN-FIS-02)
// ============================================================

public static class RejectionCatalog
{
    private static readonly Dictionary<string, (string Message, string Action)> Known = new()
    {
        ["108"] = ("A SEFAZ está fora do ar no momento.", "Tente reenviar em alguns minutos. NFC-e entra em contingência automaticamente."),
        ["204"] = ("Esta nota já foi enviada (duplicidade).", "Consulte a situação: a nota pode já estar autorizada."),
        ["207"] = ("CNPJ do emitente inválido.", "Confira o CNPJ da empresa em Configurações → Dados da empresa."),
        ["208"] = ("CNPJ do destinatário inválido.", "Corrija o CNPJ no cadastro do cliente e reenvie."),
        ["237"] = ("CPF do destinatário inválido.", "Corrija o CPF no cadastro do cliente (ou emita sem CPF na NFC-e) e reenvie."),
        ["301"] = ("Uso denegado: irregularidade fiscal do emitente.", "Regularize a inscrição estadual junto à SEFAZ antes de emitir."),
        ["539"] = ("Número da nota já usado com outra chave.", "Ajuste o próximo número da série em Fiscal → Configuração ou inutilize a faixa."),
        ["610"] = ("O total da nota não confere com a soma dos itens.", "Reenvie: o total é recalculado a partir dos itens do pedido."),
        ["778"] = ("NCM inexistente {item}.", "Corrija o NCM no cadastro do produto (8 dígitos da tabela TIPI) e clique em Reenviar."),
        ["806"] = ("Operação com ICMS-ST sem informação do CEST {item}.", "Informe o CEST no cadastro do produto e reenvie."),
    };

    public static (string Message, string Action) Translate(string code, string? item)
    {
        if (Known.TryGetValue(code, out var known))
        {
            return (known.Message.Replace("{item}", item is null ? string.Empty : $"no item \"{item}\"").Replace(" .", ".").Trim(), known.Action);
        }

        return ($"A SEFAZ recusou a nota (código {code}).", "Confira os dados do pedido e do cadastro e reenvie; se persistir, fale com o suporte informando o código.");
    }
}

// ============================================================
// DTOs
// ============================================================

public sealed record FiscalSeriesDto(string Type, int Series, long NextNumber);

public sealed record AutoIssueRuleDto(string Channel, string Type);

public sealed record FiscalConfigDto(
    Guid? EstablishmentId,
    string Regime,
    string Environment,
    string Provider,
    bool ProviderSupportsProduction,
    string StateCode,
    string? StateRegistration,
    string? MunicipalRegistration,
    string? MunicipalServiceCode,
    DateTimeOffset? CertificateExpiresAt,
    string? CertificateSubject,
    int? CertificateDaysLeft,
    bool CertificateAlert,
    string? CscId,
    string? CscTokenLast4,
    string? AccountantEmail,
    bool SimulateSefazOutage,
    IReadOnlyList<FiscalSeriesDto> Series,
    IReadOnlyList<AutoIssueRuleDto> AutoIssue,
    IReadOnlyList<string> ProductionChecklistMissing);

public sealed record TaxRuleDto(
    Guid Id,
    string Name,
    string Operation,
    string? NcmPrefix,
    string? Regime,
    DateOnly ValidFrom,
    DateOnly? ValidUntil,
    string Cfop,
    string TaxCode,
    string PisCofinsCst,
    decimal IcmsRate,
    decimal PisRate,
    decimal CofinsRate,
    decimal IssRate,
    decimal CbsRate,
    decimal IbsRate,
    decimal IsRate,
    bool IsPreset);

public sealed record FiscalItemDto(int Index, string Code, string Name, string Ncm, string Cfop, string TaxCode, string Unit, decimal Quantity, decimal UnitPrice, decimal Discount, decimal Total, decimal Icms, decimal Pis, decimal Cofins, decimal Iss, decimal Cbs, decimal Ibs, decimal Is);

public sealed record CorrectionLetterDto(int Sequence, string Text, string Protocol, DateTimeOffset At);

public sealed record FiscalDocumentDto(
    Guid Id,
    string Type,
    string Status,
    string Environment,
    Guid? OrderId,
    long? OrderNumber,
    int Series,
    long Number,
    string AccessKey,
    string? RecipientName,
    string? RecipientDocument,
    decimal ProductsTotal,
    decimal ServicesTotal,
    decimal Discount,
    decimal Freight,
    decimal Total,
    decimal TaxesTotal,
    string? Protocol,
    string? RejectionCode,
    string? RejectionMessage,
    string? SuggestedAction,
    bool Contingency,
    string? ContingencyReason,
    DateTimeOffset IssuedAt,
    DateTimeOffset? AuthorizedAt,
    DateTimeOffset? CanceledAt,
    string? CancelReason,
    bool CanCancel,
    bool CanCorrect,
    Guid? RelatedDocumentId,
    IReadOnlyList<FiscalItemDto> Items,
    IReadOnlyList<CorrectionLetterDto> Corrections);

public sealed record FiscalDocumentListItemDto(Guid Id, string Type, string Status, long Number, int Series, long? OrderNumber, string? RecipientName, decimal Total, DateTimeOffset IssuedAt, string? RejectionMessage, bool Contingency);

public sealed record NumberDisablementDto(Guid Id, string Type, int Series, long FromNumber, long ToNumber, string Reason, string Protocol, DateTimeOffset At);

public sealed record TaxSimulationDto(string Operation, string? Ncm, string? RuleName, string? Cfop, string? TaxCode, decimal Base, decimal Icms, decimal Pis, decimal Cofins, decimal Iss, decimal Cbs, decimal Ibs, decimal Is, decimal TotalTaxes);

public sealed record FiscalMonthSummaryDto(string Month, int Authorized, int Canceled, int Rejected, decimal Total, decimal Taxes);

internal static class FiscalMapping
{
    public static FiscalConfigDto ToDto(FiscalConfig c, Guid? establishmentId, IFiscalProvider provider, bool hasHomologationTest, DateTimeOffset now) => new(
        establishmentId, c.Regime.ToString(), c.Environment.ToString(), provider.Code, provider.SupportsProduction, c.StateCode, c.StateRegistration,
        c.MunicipalRegistration, c.MunicipalServiceCode, c.CertificateExpiresAt, c.CertificateSubject, c.CertificateDaysLeft(now),
        c.CertificateDaysLeft(now) is { } d && d <= 30, c.CscId, c.CscTokenLast4, c.AccountantEmail, c.SimulateSefazOutage,
        c.Series.OrderBy(s => s.Type).Select(s => new FiscalSeriesDto(s.Type.ToString(), s.Series, s.NextNumber)).ToList(),
        c.AutoIssue.Select(a => new AutoIssueRuleDto(a.Channel, a.Type.ToString())).ToList(),
        c.ProductionChecklist(hasHomologationTest, now));

    public static TaxRuleDto ToDto(TaxRule r) => new(r.Id, r.Name, r.Operation.ToString(), r.NcmPrefix, r.Regime?.ToString(), r.ValidFrom, r.ValidUntil, r.Cfop, r.TaxCode, r.PisCofinsCst,
        r.IcmsRate, r.PisRate, r.CofinsRate, r.IssRate, r.CbsRate, r.IbsRate, r.IsRate, r.IsPreset);

    public static FiscalDocumentDto ToDto(FiscalDocument d, DateTimeOffset now) => new(
        d.Id, d.Type.ToString(), d.Status.ToString(), d.Environment.ToString(), d.OrderId, d.OrderNumber, d.Series, d.Number, d.AccessKey,
        d.Recipient.Name, d.Recipient.Document, d.ProductsTotal, d.ServicesTotal, d.Discount, d.Freight, d.Total, d.TaxesTotal, d.Protocol,
        d.RejectionCode, d.RejectionMessage, d.SuggestedAction, d.Contingency, d.ContingencyReason, d.IssuedAt, d.AuthorizedAt, d.CanceledAt, d.CancelReason,
        d.CanCancel(now).IsSuccess, d.Type == FiscalDocumentType.Nfe && d.Status == FiscalDocumentStatus.Authorized && now - (d.AuthorizedAt ?? d.IssuedAt) <= FiscalDocument.CorrectionWindow && d.Corrections.Count < FiscalDocument.MaxCorrections,
        d.RelatedDocumentId,
        d.Items.Select(i => new FiscalItemDto(i.Index, i.Code, i.Name, i.Ncm, i.Cfop, i.TaxCode, i.Unit, i.Quantity, i.UnitPrice, i.Discount, i.Total, i.Icms, i.Pis, i.Cofins, i.Iss, i.Cbs, i.Ibs, i.Is)).ToList(),
        d.Corrections.Select(c => new CorrectionLetterDto(c.Sequence, c.Text, c.Protocol, c.At)).ToList());

    public static FiscalDocumentListItemDto ToListItem(FiscalDocument d) =>
        new(d.Id, d.Type.ToString(), d.Status.ToString(), d.Number, d.Series, d.OrderNumber, d.Recipient.Name, d.Total, d.IssuedAt, d.RejectionMessage, d.Contingency);

    public static IssuedInvoiceSummary ToSummary(FiscalDocument d) => new(d.Id, d.Type.ToString(), d.Status.ToString(), d.Number, d.Series, d.AccessKey, d.RejectionMessage);

    public static Guid Key(Guid? establishmentId) => establishmentId ?? Guid.Empty;
}

// ============================================================
// Configuração (F6-BE-02) e ambiente (RN-FIS-07)
// ============================================================

public sealed record GetFiscalConfigQuery(Guid? EstablishmentId) : IQuery<FiscalConfigDto>;

internal sealed class GetFiscalConfigHandler(IFiscalRepository repository, IFiscalProvider provider, ITenantContext tenant, IClock clock) : IQueryHandler<GetFiscalConfigQuery, FiscalConfigDto>
{
    public async Task<Result<FiscalConfigDto>> Handle(GetFiscalConfigQuery r, CancellationToken cancellationToken)
    {
        var config = await repository.GetConfigAsync(FiscalMapping.Key(r.EstablishmentId), cancellationToken);
        if (config is null)
        {
            config = FiscalConfig.CreateDefault(tenant.RequireTenantId(), FiscalMapping.Key(r.EstablishmentId));
            repository.Add(config);
            await repository.SaveChangesAsync(cancellationToken);
        }

        return FiscalMapping.ToDto(config, r.EstablishmentId, provider, await repository.HasAuthorizedAsync(FiscalEnvironment.Homologation, cancellationToken), clock.UtcNow);
    }
}

public sealed record SaveFiscalConfigCommand(
    Guid? EstablishmentId,
    string Regime,
    string StateCode,
    string? StateRegistration,
    string? MunicipalRegistration,
    string? MunicipalServiceCode,
    DateTimeOffset? CertificateExpiresAt,
    string? CertificateSubject,
    string? CscId,
    string? CscToken,
    string? AccountantEmail,
    bool SimulateSefazOutage,
    IReadOnlyList<FiscalSeriesDto> Series,
    IReadOnlyList<AutoIssueRuleDto> AutoIssue) : ICommand<FiscalConfigDto>;

internal sealed class SaveFiscalConfigHandler(IFiscalRepository repository, IFiscalProvider provider, ITenantContext tenant, IClock clock) : ICommandHandler<SaveFiscalConfigCommand, FiscalConfigDto>
{
    public async Task<Result<FiscalConfigDto>> Handle(SaveFiscalConfigCommand r, CancellationToken cancellationToken)
    {
        if (!Enum.TryParse<TaxRegime>(r.Regime, true, out var regime))
        {
            return Error.Validation("fiscal.invalid_regime", "Regime tributário inválido.");
        }

        var series = new List<FiscalSeries>();
        foreach (var s in r.Series ?? [])
        {
            if (!Enum.TryParse<FiscalDocumentType>(s.Type, true, out var type))
            {
                return FiscalErrors.InvalidSeries;
            }

            series.Add(new FiscalSeries(type, s.Series, s.NextNumber));
        }

        var auto = new List<AutoIssueRule>();
        foreach (var a in r.AutoIssue ?? [])
        {
            if (!Enum.TryParse<FiscalDocumentType>(a.Type, true, out var type) || type == FiscalDocumentType.Nfse || string.IsNullOrWhiteSpace(a.Channel))
            {
                return Error.Validation("fiscal.invalid_auto_issue", "Emissão automática: escolha o canal e NF-e ou NFC-e.");
            }

            auto.Add(new AutoIssueRule(a.Channel.Trim(), type));
        }

        var key = FiscalMapping.Key(r.EstablishmentId);
        var config = await repository.GetConfigAsync(key, cancellationToken);
        if (config is null)
        {
            config = FiscalConfig.CreateDefault(tenant.RequireTenantId(), key);
            repository.Add(config);
        }

        var result = config.Update(regime, r.StateCode, r.StateRegistration, r.MunicipalRegistration, r.MunicipalServiceCode, r.CertificateExpiresAt, r.CertificateSubject,
            r.CscId, r.CscToken, r.AccountantEmail, r.SimulateSefazOutage, series, auto);
        if (result.IsFailure)
        {
            return result.Error;
        }

        await repository.SaveChangesAsync(cancellationToken);
        return FiscalMapping.ToDto(config, r.EstablishmentId, provider, await repository.HasAuthorizedAsync(FiscalEnvironment.Homologation, cancellationToken), clock.UtcNow);
    }
}

public sealed record SwitchFiscalEnvironmentCommand(Guid? EstablishmentId, string Environment) : ICommand<FiscalConfigDto>;

internal sealed class SwitchFiscalEnvironmentHandler(IFiscalRepository repository, IFiscalProvider provider, IClock clock) : ICommandHandler<SwitchFiscalEnvironmentCommand, FiscalConfigDto>
{
    public async Task<Result<FiscalConfigDto>> Handle(SwitchFiscalEnvironmentCommand r, CancellationToken cancellationToken)
    {
        var config = await repository.GetConfigAsync(FiscalMapping.Key(r.EstablishmentId), cancellationToken);
        if (config is null || !Enum.TryParse<FiscalEnvironment>(r.Environment, true, out var target))
        {
            return FiscalErrors.NotFound;
        }

        var tested = await repository.HasAuthorizedAsync(FiscalEnvironment.Homologation, cancellationToken);
        var result = config.SwitchEnvironment(target, provider.SupportsProduction, tested, clock.UtcNow);
        if (result.IsFailure)
        {
            return result.Error;
        }

        await repository.SaveChangesAsync(cancellationToken);
        return FiscalMapping.ToDto(config, r.EstablishmentId, provider, tested, clock.UtcNow);
    }
}

// ============================================================
// Regras tributárias (F6-BE-03)
// ============================================================

public sealed record ListTaxRulesQuery : IQuery<IReadOnlyList<TaxRuleDto>>;

internal sealed class ListTaxRulesHandler(IFiscalRepository repository) : IQueryHandler<ListTaxRulesQuery, IReadOnlyList<TaxRuleDto>>
{
    public async Task<Result<IReadOnlyList<TaxRuleDto>>> Handle(ListTaxRulesQuery request, CancellationToken cancellationToken)
    {
        IReadOnlyList<TaxRuleDto> list = (await repository.ListRulesAsync(cancellationToken)).OrderBy(r => r.Operation).ThenBy(r => r.NcmPrefix).ThenByDescending(r => r.ValidFrom).Select(FiscalMapping.ToDto).ToList();
        return Result.Success(list);
    }
}

public sealed record SaveTaxRuleCommand(
    Guid? Id,
    string Name,
    string Operation,
    string? NcmPrefix,
    string? Regime,
    DateOnly ValidFrom,
    DateOnly? ValidUntil,
    string? Cfop,
    string? TaxCode,
    string? PisCofinsCst,
    decimal IcmsRate,
    decimal PisRate,
    decimal CofinsRate,
    decimal IssRate,
    decimal CbsRate,
    decimal IbsRate,
    decimal IsRate) : ICommand<TaxRuleDto>;

internal sealed class SaveTaxRuleHandler(IFiscalRepository repository, ITenantContext tenant) : ICommandHandler<SaveTaxRuleCommand, TaxRuleDto>
{
    public async Task<Result<TaxRuleDto>> Handle(SaveTaxRuleCommand r, CancellationToken cancellationToken)
    {
        if (!Enum.TryParse<TaxOperation>(r.Operation, true, out var operation))
        {
            return FiscalErrors.InvalidRule("Operação inválida.");
        }

        TaxRegime? regime = string.IsNullOrWhiteSpace(r.Regime) ? null : Enum.TryParse<TaxRegime>(r.Regime, true, out var g) ? g : null;
        var data = new TaxRuleData(r.Name, operation, r.NcmPrefix, regime, r.ValidFrom, r.ValidUntil, r.Cfop, r.TaxCode, r.PisCofinsCst,
            new TaxRates(r.IcmsRate, r.PisRate, r.CofinsRate, r.IssRate, r.CbsRate, r.IbsRate, r.IsRate));
        TaxRule rule;
        if (r.Id is { } id)
        {
            var existing = await repository.GetRuleAsync(id, cancellationToken);
            if (existing is null)
            {
                return FiscalErrors.NotFound;
            }

            var updated = existing.Update(data);
            if (updated.IsFailure)
            {
                return updated.Error;
            }

            rule = existing;
        }
        else
        {
            var created = TaxRule.Create(tenant.RequireTenantId(), data);
            if (created.IsFailure)
            {
                return created.Error;
            }

            rule = created.Value;
            repository.Add(rule);
        }

        await repository.SaveChangesAsync(cancellationToken);
        return FiscalMapping.ToDto(rule);
    }
}

public sealed record DeleteTaxRuleCommand(Guid Id) : ICommand;

internal sealed class DeleteTaxRuleHandler(IFiscalRepository repository) : ICommandHandler<DeleteTaxRuleCommand>
{
    public async Task<Result> Handle(DeleteTaxRuleCommand r, CancellationToken cancellationToken)
    {
        var rule = await repository.GetRuleAsync(r.Id, cancellationToken);
        if (rule is null)
        {
            return FiscalErrors.NotFound;
        }

        repository.Remove(rule);
        await repository.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

/// <summary>Aplica os presets (Simples, Presumido, CBS/IBS 2026) que ainda não existem.</summary>
public sealed record ApplyTaxPresetsCommand : ICommand<IReadOnlyList<TaxRuleDto>>;

internal sealed class ApplyTaxPresetsHandler(IFiscalRepository repository, ITenantContext tenant) : ICommandHandler<ApplyTaxPresetsCommand, IReadOnlyList<TaxRuleDto>>
{
    public async Task<Result<IReadOnlyList<TaxRuleDto>>> Handle(ApplyTaxPresetsCommand request, CancellationToken cancellationToken)
    {
        var existing = await repository.ListRulesAsync(cancellationToken);
        foreach (var preset in TaxEngine.SimplesPresets().Where(p => existing.All(e => e.Name != p.Name)))
        {
            repository.Add(TaxRule.Create(tenant.RequireTenantId(), preset, preset: true).Value);
        }

        await repository.SaveChangesAsync(cancellationToken);
        IReadOnlyList<TaxRuleDto> list = (await repository.ListRulesAsync(cancellationToken)).Select(FiscalMapping.ToDto).ToList();
        return Result.Success(list);
    }
}

/// <summary>Simulador para a ajuda de NCM no cadastro do item: qual regra vale e quanto de tributo sai.</summary>
public sealed record SimulateTaxesQuery(string? Ncm, string Operation, decimal Amount, Guid? EstablishmentId) : IQuery<TaxSimulationDto>;

internal sealed class SimulateTaxesHandler(IFiscalRepository repository, IClock clock) : IQueryHandler<SimulateTaxesQuery, TaxSimulationDto>
{
    public async Task<Result<TaxSimulationDto>> Handle(SimulateTaxesQuery r, CancellationToken cancellationToken)
    {
        if (!Enum.TryParse<TaxOperation>(r.Operation, true, out var operation) || r.Amount < 0)
        {
            return FiscalErrors.InvalidRule("Operação ou valor inválido.");
        }

        var regime = (await repository.GetConfigAsync(FiscalMapping.Key(r.EstablishmentId), cancellationToken))?.Regime ?? TaxRegime.SimplesNacional;
        var ncm = new string((r.Ncm ?? string.Empty).Where(char.IsDigit).ToArray());
        var rule = TaxEngine.Pick(await repository.ListRulesAsync(cancellationToken), operation, ncm, regime, DateOnly.FromDateTime(clock.UtcNow.UtcDateTime));
        if (rule is null)
        {
            return new TaxSimulationDto(operation.ToString(), ncm, null, null, null, r.Amount, 0, 0, 0, 0, 0, 0, 0, 0);
        }

        var t = TaxEngine.Apply(rule, r.Amount);
        return new TaxSimulationDto(operation.ToString(), ncm, rule.Name, t.Cfop, t.TaxCode, t.Base, t.Icms, t.Pis, t.Cofins, t.Iss, t.Cbs, t.Ibs, t.Is, t.TotalTaxes);
    }
}

// ============================================================
// Emissão (F6-BE-04 e F6-BE-07)
// ============================================================

/// <summary>Monta as notas do pedido: produtos em NF-e/NFC-e e serviços em NFS-e (venda mista — RN-FIS-03).</summary>
public sealed class FiscalIssuance(
    ITenantContext tenant,
    IFiscalRepository repository,
    ISalesFiscalQueries sales,
    ICatalogQueries catalog,
    ICustomerQueries customers,
    IOrganizationQueries organization,
    IEventBus bus,
    IClock clock)
{
    public async Task<Result<IReadOnlyList<FiscalDocument>>> IssueAsync(Guid orderId, FiscalDocumentType? requested, string? recipientDocument, string? recipientName, string? recipientEmail, CancellationToken cancellationToken)
    {
        var order = await sales.GetOrderAsync(orderId, cancellationToken);
        if (order is null || order.Status == "Canceled")
        {
            return FiscalErrors.OrderNotFound;
        }

        var existing = await repository.ListByOrderAsync(orderId, cancellationToken);
        var active = existing.Where(d => d.Status is not (FiscalDocumentStatus.Canceled or FiscalDocumentStatus.Rejected)).ToList();

        var snapshots = (await catalog.GetForSaleAsync(order.Lines.Select(l => (l.ItemId, l.VariantId)), cancellationToken))
            .DistinctBy(s => (s.ItemId, s.VariantId)).ToDictionary(s => (s.ItemId, s.VariantId));
        bool IsService(FiscalOrderLine l) => snapshots.TryGetValue((l.ItemId, l.VariantId), out var s) && s.Type == "Service";
        var productLines = order.Lines.Where(l => !IsService(l)).ToList();
        var serviceLines = order.Lines.Where(IsService).ToList();

        // Destinatário: o informado (CPF na nota) ou o do cadastro do cliente do pedido.
        var customer = order.CustomerId is { } cid ? await customers.GetAsync(cid, cancellationToken) : null;
        var document = new string((recipientDocument ?? customer?.Document ?? string.Empty).Where(char.IsDigit).ToArray());
        var recipient = new FiscalRecipient(
            string.IsNullOrWhiteSpace(recipientName) ? customer?.Name ?? order.CustomerName : recipientName.Trim(),
            document.Length == 0 ? null : document,
            string.IsNullOrWhiteSpace(recipientEmail) ? customer?.Email : recipientEmail.Trim());

        var productType = requested is FiscalDocumentType.Nfe ? FiscalDocumentType.Nfe : FiscalDocumentType.Nfce;
        var plan = new List<(FiscalDocumentType Type, List<FiscalOrderLine> Lines)>();
        if (requested != FiscalDocumentType.Nfse && productLines.Count > 0)
        {
            plan.Add((productType, productLines));
        }

        if (serviceLines.Count > 0)
        {
            plan.Add((FiscalDocumentType.Nfse, serviceLines));
        }

        plan = plan.Where(p => active.All(a => a.Type != p.Type)).ToList();
        if (plan.Count == 0)
        {
            return active.Count > 0 ? FiscalErrors.AlreadyIssued : FiscalErrors.NoItems;
        }

        if (plan.Any(p => p.Type == FiscalDocumentType.Nfe) && recipient.Document is null)
        {
            return FiscalErrors.NfeNeedsRecipient;
        }

        var key = FiscalMapping.Key(order.EstablishmentId);
        var rules = await repository.ListRulesAsync(cancellationToken);
        var company = await organization.GetCompanyProfileAsync(order.EstablishmentId, cancellationToken);
        var now = clock.UtcNow;
        var today = DateOnly.FromDateTime(now.UtcDateTime);

        return await repository.InTransactionAsync<IReadOnlyList<FiscalDocument>>(async () =>
        {
            var config = await repository.LockConfigAsync(key, cancellationToken);
            var outOfState = order.Address is { } a && !string.Equals(a.State, config.StateCode, StringComparison.OrdinalIgnoreCase);
            var created = new List<FiscalDocument>();
            foreach (var (type, lines) in plan)
            {
                var items = new List<FiscalItem>();
                foreach (var (line, index) in lines.Select((l, i) => (l, i + 1)))
                {
                    var snap = snapshots.GetValueOrDefault((line.ItemId, line.VariantId));
                    var ncm = new string((snap?.Ncm ?? line.Ncm ?? string.Empty).Where(char.IsDigit).ToArray());
                    var operation = type == FiscalDocumentType.Nfse ? TaxOperation.Service : outOfState && type == FiscalDocumentType.Nfe ? TaxOperation.SaleOutOfState : TaxOperation.SaleInState;
                    var rule = TaxEngine.Pick(rules, operation, ncm, config.Regime, today);
                    if (rule is null)
                    {
                        return FiscalErrors.NoRule;
                    }

                    var taxed = TaxEngine.Apply(rule, line.Total);
                    items.Add(new FiscalItem(index, line.ItemId, line.Sku ?? line.ItemId.ToString("N")[..8], line.Name, ncm, taxed.Cfop, taxed.TaxCode, line.Unit, line.Quantity, line.UnitPrice,
                        line.Discount, line.Total, taxed.Icms, taxed.Pis, taxed.Cofins, taxed.Iss, taxed.Cbs, taxed.Ibs, taxed.Is));
                }

                var (series, number) = config.TakeNumber(type);
                var doc = FiscalDocument.Create(tenant.RequireTenantId(), type, config.Environment, order.EstablishmentId, order.OrderId, order.Number, series, number, recipient,
                    items, lines.Sum(l => l.Discount), type == plan[0].Type ? order.Freight : 0m, now);
                doc.SetAccessKey(type == FiscalDocumentType.Nfse
                    ? Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(4))
                    : AccessKeys.Build(config.UfCode, now, company?.Document ?? string.Empty, type, series, number, false, System.Security.Cryptography.RandomNumberGenerator.GetInt32(10_000_000, 99_999_999)));
                created.Add(doc);
                repository.Add(doc);
            }

            if (created.Count == 2)
            {
                created[1].LinkRelated(created[0].Id);
                created[0].LinkRelated(created[1].Id);
            }

            // RN-FIS-01: a emissão vai para a fila (Outbox) — o pedido não espera a SEFAZ.
            foreach (var doc in created)
            {
                bus.Publish(new FiscalDocumentQueuedIntegrationEvent(doc.TenantId, doc.Id));
            }

            await repository.SaveChangesAsync(cancellationToken);
            return Result.Success<IReadOnlyList<FiscalDocument>>(created);
        }, cancellationToken);
    }
}

public sealed record IssueFiscalDocumentCommand(Guid OrderId, string? Type, string? RecipientDocument, string? RecipientName, string? RecipientEmail) : ICommand<IReadOnlyList<FiscalDocumentDto>>;

internal sealed class IssueFiscalDocumentHandler(FiscalIssuance issuance, IClock clock) : ICommandHandler<IssueFiscalDocumentCommand, IReadOnlyList<FiscalDocumentDto>>
{
    public async Task<Result<IReadOnlyList<FiscalDocumentDto>>> Handle(IssueFiscalDocumentCommand r, CancellationToken cancellationToken)
    {
        FiscalDocumentType? type = string.IsNullOrWhiteSpace(r.Type) ? null : Enum.TryParse<FiscalDocumentType>(r.Type, true, out var t) ? t : null;
        var docs = await issuance.IssueAsync(r.OrderId, type, r.RecipientDocument, r.RecipientName, r.RecipientEmail, cancellationToken);
        if (docs.IsFailure)
        {
            return docs.Error;
        }

        IReadOnlyList<FiscalDocumentDto> list = docs.Value.Select(d => FiscalMapping.ToDto(d, clock.UtcNow)).ToList();
        return Result.Success(list);
    }
}

/// <summary>Envia a nota da fila ao provedor e aplica o resultado (autorizada, rejeitada traduzida ou contingência).</summary>
public sealed class FiscalTransmitter(
    IFiscalRepository repository,
    IFiscalProvider provider,
    IOrganizationQueries organization,
    IEventBus bus,
    IRealtimeNotifier realtime,
    IClock clock)
{
    public async Task TransmitAsync(FiscalDocument doc, CancellationToken cancellationToken)
    {
        var config = await repository.GetConfigAsync(FiscalMapping.Key(doc.EstablishmentId), cancellationToken) ?? FiscalConfig.CreateDefault(doc.TenantId, FiscalMapping.Key(doc.EstablishmentId));
        var company = await organization.GetCompanyProfileAsync(doc.EstablishmentId, cancellationToken);
        var issuer = new FiscalIssuer(company?.Name ?? "Empresa", new string((company?.Document ?? string.Empty).Where(char.IsDigit).ToArray()), company?.AddressLine, config.StateCode,
            config.StateRegistration, config.MunicipalRegistration, config.MunicipalServiceCode, config.Regime);
        var result = await provider.SendAsync(new FiscalSubmission(doc, issuer, config.SimulateSefazOutage), cancellationToken);
        var now = clock.UtcNow;
        switch (result.Outcome)
        {
            case ProviderOutcome.Authorized:
                doc.Authorize(result.Protocol ?? string.Empty, result.Xml ?? string.Empty, now);
                bus.Publish(new InvoiceAuthorizedIntegrationEvent(doc.TenantId, doc.Id, doc.OrderId, doc.Type.ToString(), doc.Number, doc.AccessKey));
                break;
            case ProviderOutcome.Contingency:
                doc.EnterContingency(result.Message ?? "SEFAZ indisponível", result.Xml ?? string.Empty);
                break;
            default:
                var item = result.Message;
                var (message, action) = RejectionCatalog.Translate(result.Code ?? "999", item);
                doc.Reject(result.Code ?? "999", message, action, result.Xml);
                bus.Publish(new InvoiceRejectedIntegrationEvent(doc.TenantId, doc.Id, doc.OrderId, doc.Type.ToString(), result.Code ?? "999", message));
                break;
        }

        await repository.SaveChangesAsync(cancellationToken);
        try
        {
            await realtime.SendToTenantAsync(doc.TenantId, "fiscal", "document.updated", new { doc.Id, doc.OrderId, Status = doc.Status.ToString() }, cancellationToken);
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            // Tempo real é melhor esforço: a tela também consulta a situação.
        }
    }
}

internal sealed class FiscalDocumentQueuedHandler(IFiscalRepository repository, FiscalTransmitter transmitter) : IIntegrationEventHandler<FiscalDocumentQueuedIntegrationEvent>
{
    public async Task Handle(FiscalDocumentQueuedIntegrationEvent e, CancellationToken cancellationToken)
    {
        var doc = await repository.GetDocumentAsync(e.DocumentId, cancellationToken);
        if (doc is null || doc.Status != FiscalDocumentStatus.Processing)
        {
            return;
        }

        await transmitter.TransmitAsync(doc, cancellationToken);
    }
}

/// <summary>RN-FIS-04: emissão automática quando o pedido do canal configurado é pago.</summary>
internal sealed class AutoIssueOnOrderPaidHandler(IFiscalRepository repository, ISalesFiscalQueries sales, FiscalIssuance issuance) : IIntegrationEventHandler<OrderPaidIntegrationEvent>
{
    public async Task Handle(OrderPaidIntegrationEvent e, CancellationToken cancellationToken)
    {
        var order = await sales.GetOrderAsync(e.OrderId, cancellationToken);
        if (order is null)
        {
            return;
        }

        var config = await repository.GetConfigAsync(FiscalMapping.Key(order.EstablishmentId), cancellationToken);
        if (config?.AutoIssueFor(order.Channel) is not { } type)
        {
            return;
        }

        // Já emitida (ou sem itens): o resultado é ignorado — o evento pode chegar mais de uma vez.
        await issuance.IssueAsync(e.OrderId, type, null, null, null, cancellationToken);
    }
}

internal sealed class FiscalService(FiscalIssuance issuance, IFiscalRepository repository) : IFiscalService
{
    public async Task<Result<IReadOnlyList<IssuedInvoiceSummary>>> IssueForOrderAsync(Guid orderId, string? recipientDocument, CancellationToken cancellationToken, bool fullInvoice = false)
    {
        var docs = await issuance.IssueAsync(orderId, fullInvoice ? FiscalDocumentType.Nfe : FiscalDocumentType.Nfce, recipientDocument, null, null, cancellationToken);
        if (docs.IsFailure)
        {
            return docs.Error;
        }

        IReadOnlyList<IssuedInvoiceSummary> list = docs.Value.Select(FiscalMapping.ToSummary).ToList();
        return Result.Success(list);
    }

    public async Task<IReadOnlyList<IssuedInvoiceSummary>> GetForOrderAsync(Guid orderId, CancellationToken cancellationToken) =>
        (await repository.ListByOrderAsync(orderId, cancellationToken)).Select(FiscalMapping.ToSummary).ToList();
}

/// <summary>Reenviar nota rejeitada depois de corrigir o cadastro (NCM, CPF): recalcula itens com o cadastro atual.</summary>
public sealed record RetryFiscalDocumentCommand(Guid Id, string? RecipientDocument) : ICommand<FiscalDocumentDto>;

internal sealed class RetryFiscalDocumentHandler(IFiscalRepository repository, ICatalogQueries catalog, IEventBus bus, IClock clock) : ICommandHandler<RetryFiscalDocumentCommand, FiscalDocumentDto>
{
    public async Task<Result<FiscalDocumentDto>> Handle(RetryFiscalDocumentCommand r, CancellationToken cancellationToken)
    {
        var doc = await repository.GetDocumentAsync(r.Id, cancellationToken);
        if (doc is null)
        {
            return FiscalErrors.NotFound;
        }

        var snapshots = (await catalog.GetForSaleAsync(doc.Items.Select(i => (i.ItemId, (Guid?)null)), cancellationToken)).DistinctBy(s => s.ItemId).ToDictionary(s => s.ItemId);
        var items = doc.Items.Select(i => snapshots.TryGetValue(i.ItemId, out var s) && !string.IsNullOrWhiteSpace(s.Ncm) ? i with { Ncm = new string(s.Ncm.Where(char.IsDigit).ToArray()) } : i).ToList();
        var document = new string((r.RecipientDocument ?? doc.Recipient.Document ?? string.Empty).Where(char.IsDigit).ToArray());
        var retried = doc.Retry(items, doc.Recipient with { Document = document.Length == 0 ? null : document });
        if (retried.IsFailure)
        {
            return retried.Error;
        }

        bus.Publish(new FiscalDocumentQueuedIntegrationEvent(doc.TenantId, doc.Id));
        await repository.SaveChangesAsync(cancellationToken);
        return FiscalMapping.ToDto(doc, clock.UtcNow);
    }
}

// ============================================================
// Cancelamento, CC-e e inutilização (F6-BE-05 / CA-FIS-02)
// ============================================================

public sealed record CancelFiscalDocumentCommand(Guid Id, string Reason) : ICommand<FiscalDocumentDto>;

internal sealed class CancelFiscalDocumentHandler(IFiscalRepository repository, IFiscalProvider provider, IEventBus bus, IClock clock) : ICommandHandler<CancelFiscalDocumentCommand, FiscalDocumentDto>
{
    public async Task<Result<FiscalDocumentDto>> Handle(CancelFiscalDocumentCommand r, CancellationToken cancellationToken)
    {
        var doc = await repository.GetDocumentAsync(r.Id, cancellationToken);
        if (doc is null)
        {
            return FiscalErrors.NotFound;
        }

        var now = clock.UtcNow;
        var allowed = doc.CanCancel(now);
        if (allowed.IsFailure)
        {
            return allowed.Error;
        }

        if ((r.Reason ?? string.Empty).Trim().Length is < 15 or > 255)
        {
            return FiscalErrors.JustificationLength;
        }

        var result = await provider.CancelAsync(doc, r.Reason!.Trim(), cancellationToken);
        if (result.Outcome != ProviderOutcome.Authorized)
        {
            var (message, _) = RejectionCatalog.Translate(result.Code ?? "999", null);
            return Error.Validation("fiscal.cancel_rejected", message);
        }

        var canceled = doc.Cancel(r.Reason, result.Protocol ?? string.Empty, now);
        if (canceled.IsFailure)
        {
            return canceled.Error;
        }

        bus.Publish(new InvoiceCanceledIntegrationEvent(doc.TenantId, doc.Id, doc.OrderId, doc.Type.ToString()));
        await repository.SaveChangesAsync(cancellationToken);
        return FiscalMapping.ToDto(doc, now);
    }
}

public sealed record CorrectFiscalDocumentCommand(Guid Id, string Text) : ICommand<FiscalDocumentDto>;

internal sealed class CorrectFiscalDocumentHandler(IFiscalRepository repository, IFiscalProvider provider, IClock clock) : ICommandHandler<CorrectFiscalDocumentCommand, FiscalDocumentDto>
{
    public async Task<Result<FiscalDocumentDto>> Handle(CorrectFiscalDocumentCommand r, CancellationToken cancellationToken)
    {
        var doc = await repository.GetDocumentAsync(r.Id, cancellationToken);
        if (doc is null)
        {
            return FiscalErrors.NotFound;
        }

        var now = clock.UtcNow;
        var allowed = doc.CanCorrect(r.Text, now);
        if (allowed.IsFailure)
        {
            return allowed.Error;
        }

        var result = await provider.CorrectAsync(doc, r.Text.Trim(), doc.Corrections.Count + 1, cancellationToken);
        var added = doc.AddCorrection(r.Text, result.Protocol ?? string.Empty, now);
        if (added.IsFailure)
        {
            return added.Error;
        }

        await repository.SaveChangesAsync(cancellationToken);
        return FiscalMapping.ToDto(doc, now);
    }
}

public sealed record DisableNumbersCommand(Guid? EstablishmentId, string Type, int Series, long FromNumber, long ToNumber, string Reason) : ICommand<NumberDisablementDto>;

internal sealed class DisableNumbersHandler(IFiscalRepository repository, IFiscalProvider provider, ITenantContext tenant, IClock clock) : ICommandHandler<DisableNumbersCommand, NumberDisablementDto>
{
    public async Task<Result<NumberDisablementDto>> Handle(DisableNumbersCommand r, CancellationToken cancellationToken)
    {
        if (!Enum.TryParse<FiscalDocumentType>(r.Type, true, out var type))
        {
            return FiscalErrors.InvalidRange;
        }

        var check = NumberDisablement.Create(tenant.RequireTenantId(), type, r.Series, r.FromNumber, r.ToNumber, r.Reason, "-", clock.UtcNow);
        if (check.IsFailure)
        {
            return check.Error;
        }

        if (await repository.NumbersUsedAsync(type, r.Series, r.FromNumber, r.ToNumber, cancellationToken))
        {
            return FiscalErrors.NumbersInUse;
        }

        var result = await provider.DisableAsync(type, r.Series, r.FromNumber, r.ToNumber, r.Reason.Trim(), cancellationToken);
        var entry = NumberDisablement.Create(tenant.RequireTenantId(), type, r.Series, r.FromNumber, r.ToNumber, r.Reason, result.Protocol ?? string.Empty, clock.UtcNow).Value;
        repository.Add(entry);
        await repository.SaveChangesAsync(cancellationToken);
        return new NumberDisablementDto(entry.Id, entry.Type.ToString(), entry.Series, entry.FromNumber, entry.ToNumber, entry.Reason, entry.Protocol, entry.At);
    }
}

public sealed record ListDisablementsQuery : IQuery<IReadOnlyList<NumberDisablementDto>>;

internal sealed class ListDisablementsHandler(IFiscalRepository repository) : IQueryHandler<ListDisablementsQuery, IReadOnlyList<NumberDisablementDto>>
{
    public async Task<Result<IReadOnlyList<NumberDisablementDto>>> Handle(ListDisablementsQuery request, CancellationToken cancellationToken)
    {
        IReadOnlyList<NumberDisablementDto> list = (await repository.ListDisablementsAsync(cancellationToken)).OrderByDescending(d => d.At)
            .Select(e => new NumberDisablementDto(e.Id, e.Type.ToString(), e.Series, e.FromNumber, e.ToNumber, e.Reason, e.Protocol, e.At)).ToList();
        return Result.Success(list);
    }
}

/// <summary>F6-BE-09: transmite as NFC-e emitidas em contingência quando a SEFAZ volta.</summary>
public sealed record TransmitContingencyCommand : ICommand<int>;

internal sealed class TransmitContingencyHandler(IFiscalRepository repository, FiscalTransmitter transmitter) : ICommandHandler<TransmitContingencyCommand, int>
{
    public async Task<Result<int>> Handle(TransmitContingencyCommand request, CancellationToken cancellationToken)
    {
        var pending = await repository.ListContingencyAsync(cancellationToken);
        var sent = 0;
        foreach (var doc in pending)
        {
            await transmitter.TransmitAsync(doc, cancellationToken);
            if (doc.Status == FiscalDocumentStatus.Authorized)
            {
                sent++;
            }
        }

        return sent;
    }
}

// ============================================================
// Consulta, XML, DANFE (F6-FE-02)
// ============================================================

public sealed record ListFiscalDocumentsQuery(FiscalDocumentFilter Filter, int Page = 1, int PageSize = 25) : IQuery<PagedResult<FiscalDocumentListItemDto>>;

internal sealed class ListFiscalDocumentsHandler(IFiscalRepository repository) : IQueryHandler<ListFiscalDocumentsQuery, PagedResult<FiscalDocumentListItemDto>>
{
    public async Task<Result<PagedResult<FiscalDocumentListItemDto>>> Handle(ListFiscalDocumentsQuery r, CancellationToken cancellationToken)
    {
        var page = await repository.SearchAsync(r.Filter, new PageRequest(r.Page, r.PageSize), cancellationToken);
        return new PagedResult<FiscalDocumentListItemDto>(page.Items.Select(FiscalMapping.ToListItem).ToList(), page.Page, page.PageSize, page.TotalCount);
    }
}

public sealed record GetFiscalDocumentQuery(Guid Id) : IQuery<FiscalDocumentDto>;

internal sealed class GetFiscalDocumentHandler(IFiscalRepository repository, IClock clock) : IQueryHandler<GetFiscalDocumentQuery, FiscalDocumentDto>
{
    public async Task<Result<FiscalDocumentDto>> Handle(GetFiscalDocumentQuery r, CancellationToken cancellationToken) =>
        await repository.GetDocumentAsync(r.Id, cancellationToken) is { } d ? FiscalMapping.ToDto(d, clock.UtcNow) : FiscalErrors.NotFound;
}

public sealed record ListOrderFiscalDocumentsQuery(Guid OrderId) : IQuery<IReadOnlyList<FiscalDocumentDto>>;

internal sealed class ListOrderFiscalDocumentsHandler(IFiscalRepository repository, IClock clock) : IQueryHandler<ListOrderFiscalDocumentsQuery, IReadOnlyList<FiscalDocumentDto>>
{
    public async Task<Result<IReadOnlyList<FiscalDocumentDto>>> Handle(ListOrderFiscalDocumentsQuery r, CancellationToken cancellationToken)
    {
        IReadOnlyList<FiscalDocumentDto> list = (await repository.ListByOrderAsync(r.OrderId, cancellationToken)).OrderBy(d => d.IssuedAt).Select(d => FiscalMapping.ToDto(d, clock.UtcNow)).ToList();
        return Result.Success(list);
    }
}

public sealed record FiscalFile(string FileName, string ContentType, byte[] Content);

public sealed record GetFiscalXmlQuery(Guid Id) : IQuery<FiscalFile>;

internal sealed class GetFiscalXmlHandler(IFiscalRepository repository) : IQueryHandler<GetFiscalXmlQuery, FiscalFile>
{
    public async Task<Result<FiscalFile>> Handle(GetFiscalXmlQuery r, CancellationToken cancellationToken)
    {
        var doc = await repository.GetDocumentAsync(r.Id, cancellationToken);
        if (doc?.Xml is not { Length: > 0 } xml)
        {
            return FiscalErrors.NotFound;
        }

        return new FiscalFile($"{FileStem(doc)}.xml", "application/xml", Encoding.UTF8.GetBytes(xml));
    }

    internal static string FileStem(FiscalDocument d) => d.Type == FiscalDocumentType.Nfse ? $"NFSe-{d.Series}-{d.Number}" : $"{d.AccessKey}-{(d.Type == FiscalDocumentType.Nfce ? "nfce" : "nfe")}";
}

public sealed record GetDanfeQuery(Guid Id) : IQuery<FiscalFile>;

internal sealed class GetDanfeHandler(IFiscalRepository repository, IOrganizationQueries organization) : IQueryHandler<GetDanfeQuery, FiscalFile>
{
    public async Task<Result<FiscalFile>> Handle(GetDanfeQuery r, CancellationToken cancellationToken)
    {
        var doc = await repository.GetDocumentAsync(r.Id, cancellationToken);
        if (doc is null || doc.Status is FiscalDocumentStatus.Processing or FiscalDocumentStatus.Rejected or FiscalDocumentStatus.Draft)
        {
            return FiscalErrors.NotFound;
        }

        var company = await organization.GetCompanyProfileAsync(doc.EstablishmentId, cancellationToken);
        return new FiscalFile($"{GetFiscalXmlHandler.FileStem(doc)}.html", "text/html; charset=utf-8", Encoding.UTF8.GetBytes(Danfe.Html(doc, company)));
    }
}

/// <summary>DANFE em HTML para imprimir no navegador (NFC-e 80 mm; NF-e/NFS-e em A4 simplificado).</summary>
public static class Danfe
{
    private static string E(string? v) => System.Net.WebUtility.HtmlEncode(v ?? string.Empty);

    private static string Money(decimal v) => v.ToString("C", CultureInfo.GetCultureInfo("pt-BR"));

    public static string FormatKey(string key) => string.Join(' ', Enumerable.Range(0, (key.Length + 3) / 4).Select(i => key.Substring(i * 4, Math.Min(4, key.Length - (i * 4)))));

    public static string Html(FiscalDocument d, CompanyProfile? company)
    {
        var homolog = d.Environment == FiscalEnvironment.Homologation;
        var narrow = d.Type == FiscalDocumentType.Nfce;
        var title = d.Type switch
        {
            FiscalDocumentType.Nfce => "DANFE NFC-e — Documento Auxiliar da Nota Fiscal de Consumidor Eletrônica",
            FiscalDocumentType.Nfe => "DANFE — Documento Auxiliar da Nota Fiscal Eletrônica",
            _ => "NFS-e — Nota Fiscal de Serviço Eletrônica",
        };
        var sb = new StringBuilder();
        sb.Append("<!doctype html><html><head><meta charset=\"utf-8\"><title>").Append(E(title)).Append("</title><style>");
        sb.Append(narrow ? "@page{size:80mm auto;margin:3mm}body{width:74mm;font:12px monospace}" : "@page{size:A4;margin:12mm}body{font:12px sans-serif}");
        sb.Append("table{width:100%;border-collapse:collapse}td,th{padding:2px;border-bottom:1px dotted #999;text-align:left}.r{text-align:right}.warn{border:2px solid #000;padding:4px;text-align:center;font-weight:bold;margin:6px 0}h1{font-size:14px}</style></head><body>");
        sb.Append("<h1>").Append(E(company?.Name)).Append("</h1><div>CNPJ ").Append(E(company?.Document)).Append("</div><div>").Append(E(company?.AddressLine)).Append("</div>");
        sb.Append("<p><b>").Append(E(title)).Append("</b></p>");
        if (homolog)
        {
            sb.Append("<div class=\"warn\">EMITIDA EM AMBIENTE DE HOMOLOGAÇÃO — SEM VALOR FISCAL</div>");
        }

        if (d.Contingency)
        {
            sb.Append("<div class=\"warn\">EMITIDA EM CONTINGÊNCIA — pendente de autorização</div>");
        }

        if (d.Status == FiscalDocumentStatus.Canceled)
        {
            sb.Append("<div class=\"warn\">NOTA CANCELADA</div>");
        }

        sb.Append("<table><tr><th>#</th><th>Descrição</th><th class=\"r\">Qtd</th><th class=\"r\">Unit.</th><th class=\"r\">Total</th></tr>");
        foreach (var i in d.Items)
        {
            sb.Append("<tr><td>").Append(i.Index).Append("</td><td>").Append(E(i.Name)).Append(d.Type == FiscalDocumentType.Nfse ? string.Empty : $"<br/><small>NCM {E(i.Ncm)} · CFOP {E(i.Cfop)}</small>")
                .Append("</td><td class=\"r\">").Append(i.Quantity.ToString("0.###", CultureInfo.GetCultureInfo("pt-BR"))).Append(' ').Append(E(i.Unit))
                .Append("</td><td class=\"r\">").Append(Money(i.UnitPrice)).Append("</td><td class=\"r\">").Append(Money(i.Total)).Append("</td></tr>");
        }

        sb.Append("</table>");
        if (d.Discount > 0)
        {
            sb.Append("<div>Descontos: ").Append(Money(d.Discount)).Append("</div>");
        }

        if (d.Freight > 0)
        {
            sb.Append("<div>Frete: ").Append(Money(d.Freight)).Append("</div>");
        }

        sb.Append("<p><b>Valor total: ").Append(Money(d.Total)).Append("</b></p>");
        sb.Append("<div>Tributos aproximados (Lei 12.741/2012): ").Append(Money(d.TaxesTotal)).Append("</div>");
        sb.Append("<p>").Append(d.Type == FiscalDocumentType.Nfse ? "Nº " : "NF-e nº ").Append(d.Number).Append(" · Série ").Append(d.Series)
            .Append(" · Emissão ").Append(E(d.IssuedAt.ToOffset(TimeSpan.FromHours(-3)).ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture))).Append("</p>");
        sb.Append("<div>").Append(d.Type == FiscalDocumentType.Nfse ? "Código de verificação" : "Chave de acesso").Append(":<br/><b>").Append(E(FormatKey(d.AccessKey))).Append("</b></div>");
        if (d.Protocol is not null)
        {
            sb.Append("<div>Protocolo: ").Append(E(d.Protocol)).Append("</div>");
        }

        sb.Append("<div>Consumidor: ").Append(E(d.Recipient.Document is null ? "NÃO IDENTIFICADO" : $"{d.Recipient.Name} — {d.Recipient.Document}")).Append("</div>");
        if (d.Type == FiscalDocumentType.Nfce)
        {
            sb.Append("<div>Consulte pela chave de acesso no portal da SEFAZ (ambiente de homologação).</div>");
        }

        foreach (var c in d.Corrections)
        {
            sb.Append("<div><small>CC-e ").Append(c.Sequence).Append(": ").Append(E(c.Text)).Append("</small></div>");
        }

        sb.Append("<script>window.onload=()=>window.print()</script></body></html>");
        return sb.ToString();
    }
}

// ============================================================
// XML por 5 anos, ZIP mensal e contador (F6-BE-08 / RN-FIS-05)
// ============================================================

public sealed record ExportFiscalMonthQuery(string Month) : IQuery<FiscalFile>;

internal sealed class ExportFiscalMonthHandler(IFiscalRepository repository) : IQueryHandler<ExportFiscalMonthQuery, FiscalFile>
{
    public async Task<Result<FiscalFile>> Handle(ExportFiscalMonthQuery r, CancellationToken cancellationToken)
    {
        if (!FiscalMonths.TryParse(r.Month, out var from, out var to))
        {
            return Error.Validation("fiscal.invalid_month", "Mês inválido (use AAAA-MM).");
        }

        var docs = await repository.ListBetweenAsync(from, to, cancellationToken);
        using var memory = new MemoryStream();
        using (var zip = new ZipArchive(memory, ZipArchiveMode.Create, leaveOpen: true))
        {
            var csv = new StringBuilder("tipo;serie;numero;chave;situacao;emissao;total;tributos\n");
            foreach (var d in docs)
            {
                csv.Append(CultureInfo.InvariantCulture, $"{d.Type};{d.Series};{d.Number};{d.AccessKey};{d.Status};{d.IssuedAt:yyyy-MM-dd HH:mm};{d.Total.ToString(CultureInfo.InvariantCulture)};{d.TaxesTotal.ToString(CultureInfo.InvariantCulture)}\n");
                if (d.Xml is { Length: > 0 } xml && d.Status is FiscalDocumentStatus.Authorized or FiscalDocumentStatus.Canceled)
                {
                    var entry = zip.CreateEntry($"{d.Type}/{GetFiscalXmlHandler.FileStem(d)}.xml", CompressionLevel.Optimal);
                    await using var stream = entry.Open();
                    await stream.WriteAsync(Encoding.UTF8.GetBytes(xml), cancellationToken);
                }
            }

            var summary = zip.CreateEntry("resumo.csv");
            await using var s = summary.Open();
            await s.WriteAsync(Encoding.UTF8.GetPreamble(), cancellationToken);
            await s.WriteAsync(Encoding.UTF8.GetBytes(csv.ToString()), cancellationToken);
        }

        return new FiscalFile($"fiscal-{r.Month}.zip", "application/zip", memory.ToArray());
    }
}

public sealed record GetFiscalMonthSummaryQuery(string Month) : IQuery<FiscalMonthSummaryDto>;

internal sealed class GetFiscalMonthSummaryHandler(IFiscalRepository repository) : IQueryHandler<GetFiscalMonthSummaryQuery, FiscalMonthSummaryDto>
{
    public async Task<Result<FiscalMonthSummaryDto>> Handle(GetFiscalMonthSummaryQuery r, CancellationToken cancellationToken)
    {
        if (!FiscalMonths.TryParse(r.Month, out var from, out var to))
        {
            return Error.Validation("fiscal.invalid_month", "Mês inválido (use AAAA-MM).");
        }

        var docs = await repository.ListBetweenAsync(from, to, cancellationToken);
        var authorized = docs.Where(d => d.Status == FiscalDocumentStatus.Authorized).ToList();
        return new FiscalMonthSummaryDto(r.Month, authorized.Count, docs.Count(d => d.Status == FiscalDocumentStatus.Canceled), docs.Count(d => d.Status == FiscalDocumentStatus.Rejected),
            authorized.Sum(d => d.Total), authorized.Sum(d => d.TaxesTotal));
    }
}

public sealed record SendFiscalMonthToAccountantCommand(string Month) : ICommand<FiscalMonthSummaryDto>;

/// <summary>Envia ao contador o resumo do mês com o caminho da área do contador para baixar o ZIP.</summary>
internal sealed class SendFiscalMonthToAccountantHandler(IFiscalRepository repository, IDispatcher dispatcher, INotificationsService notifications) : ICommandHandler<SendFiscalMonthToAccountantCommand, FiscalMonthSummaryDto>
{
    public async Task<Result<FiscalMonthSummaryDto>> Handle(SendFiscalMonthToAccountantCommand r, CancellationToken cancellationToken)
    {
        var config = await repository.GetConfigAsync(Guid.Empty, cancellationToken);
        if (config?.AccountantEmail is not { } email)
        {
            return Error.Validation("fiscal.no_accountant", "Informe o e-mail do contador em Fiscal → Configuração.");
        }

        var summary = await dispatcher.Send(new GetFiscalMonthSummaryQuery(r.Month), cancellationToken);
        if (summary.IsFailure)
        {
            return summary.Error;
        }

        var s = summary.Value;
        var body = $"Fechamento fiscal de {s.Month}: {s.Authorized} notas autorizadas ({s.Total.ToString("C", CultureInfo.GetCultureInfo("pt-BR"))}), {s.Canceled} canceladas e {s.Rejected} rejeitadas. "
            + "Baixe o ZIP com os XMLs na área do contador do painel (Fiscal → Área do contador).";
        await notifications.EnqueueAsync(new SendNotificationRequest("Email", email, $"Fechamento fiscal {s.Month}", body, "fiscal.month", null), cancellationToken);
        return s;
    }
}

/// <summary>
/// Envio automático do fechamento do mês anterior ao contador (F6-BE-08), uma vez por mês:
/// só quando há e-mail do contador e o mês ainda não foi enviado. Devolve o mês enviado ou nulo.
/// </summary>
public sealed record SendPreviousMonthToAccountantCommand : ICommand<string?>;

internal sealed class SendPreviousMonthToAccountantHandler(IFiscalRepository repository, IDispatcher dispatcher, IClock clock) : ICommandHandler<SendPreviousMonthToAccountantCommand, string?>
{
    public async Task<Result<string?>> Handle(SendPreviousMonthToAccountantCommand request, CancellationToken cancellationToken)
    {
        var config = await repository.GetConfigAsync(Guid.Empty, cancellationToken);
        var month = FiscalMonths.Previous(clock.UtcNow);
        if (config?.AccountantEmail is null || config.AccountantMonthSent == month)
        {
            return Result.Success<string?>(null);
        }

        var sent = await dispatcher.Send(new SendFiscalMonthToAccountantCommand(month), cancellationToken);
        if (sent.IsFailure)
        {
            return sent.Error;
        }

        config.MarkAccountantMonthSent(month);
        await repository.SaveChangesAsync(cancellationToken);
        return month;
    }
}

internal static class FiscalMonths
{
    /// <summary>Mês anterior (AAAA-MM) no fuso de Brasília.</summary>
    public static string Previous(DateTimeOffset nowUtc)
    {
        var local = TimeZoneInfo.ConvertTime(nowUtc, TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo"));
        return new DateTime(local.Year, local.Month, 1).AddMonths(-1).ToString("yyyy-MM", CultureInfo.InvariantCulture);
    }

    public static bool TryParse(string month, out DateTimeOffset fromUtc, out DateTimeOffset toUtc)
    {
        fromUtc = default;
        toUtc = default;
        if (!DateTime.TryParseExact(month, "yyyy-MM", CultureInfo.InvariantCulture, DateTimeStyles.None, out var first))
        {
            return false;
        }

        // Mês no fuso de Brasília convertido para UTC.
        var zone = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");
        fromUtc = new DateTimeOffset(first, zone.GetUtcOffset(first)).ToUniversalTime();
        var next = first.AddMonths(1);
        toUtc = new DateTimeOffset(next, zone.GetUtcOffset(next)).ToUniversalTime();
        return true;
    }
}

// ============================================================
// Alerta de certificado A1 (F6-BE-10)
// ============================================================

public sealed record CheckCertificateExpiryCommand : ICommand<int?>;

internal sealed class CheckCertificateExpiryHandler(IFiscalRepository repository, INotificationsService notifications, IClock clock) : ICommandHandler<CheckCertificateExpiryCommand, int?>
{
    public async Task<Result<int?>> Handle(CheckCertificateExpiryCommand request, CancellationToken cancellationToken)
    {
        var config = await repository.GetConfigAsync(Guid.Empty, cancellationToken);
        var now = clock.UtcNow;
        if (config is null)
        {
            return Result.Success<int?>(null);
        }

        var days = config.CertificateDaysLeft(now);
        if (config.NeedsCertificateAlert(now) && config.AccountantEmail is { } email)
        {
            var text = days < 0 ? "O certificado digital A1 venceu: a emissão de notas vai parar." : $"O certificado digital A1 vence em {days} dias.";
            await notifications.EnqueueAsync(new SendNotificationRequest("Email", email, "Certificado digital vencendo", $"{text} Renove com a certificadora e envie o novo certificado ao provedor fiscal.", "fiscal.certificate", null), cancellationToken);
            config.MarkCertificateAlerted(now);
            await repository.SaveChangesAsync(cancellationToken);
        }

        return Result.Success(days);
    }
}
