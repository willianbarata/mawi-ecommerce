using Mawi.SharedKernel.Domain;
using Mawi.SharedKernel.Results;

namespace Mawi.Modules.Fiscal.Domain;

public enum TaxRegime
{
    SimplesNacional = 0,
    Mei = 1,
    LucroPresumido = 2,
    LucroReal = 3,
}

public enum FiscalEnvironment
{
    /// <summary>tpAmb = 2. Único ambiente disponível nesta fase (provedor simulado).</summary>
    Homologation = 2,
    Production = 1,
}

public enum FiscalDocumentType
{
    /// <summary>Modelo 55.</summary>
    Nfe = 55,

    /// <summary>Modelo 65 (consumidor final, PDV/cardápio).</summary>
    Nfce = 65,

    /// <summary>Nota de serviço municipal.</summary>
    Nfse = 99,
}

public enum FiscalDocumentStatus
{
    Draft = 0,
    Processing = 1,
    Authorized = 2,
    Rejected = 3,
    Canceled = 4,
    Denied = 5,
    Contingency = 6,
}

/// <summary>Canal de venda → documento emitido automaticamente quando o pedido é pago (RN-FIS-04).</summary>
public sealed record AutoIssueRule(string Channel, FiscalDocumentType Type);

public sealed record FiscalSeries(FiscalDocumentType Type, int Series, long NextNumber);

// ============================================================
// Configuração fiscal (F6-BE-02) — por unidade (ou da matriz).
// ============================================================

public sealed class FiscalConfig : AggregateRoot<Guid>
{
    public static readonly string[] StateCodes = ["RO", "AC", "AM", "RR", "PA", "AP", "TO", "MA", "PI", "CE", "RN", "PB", "PE", "AL", "SE", "BA", "MG", "ES", "RJ", "SP", "PR", "SC", "RS", "MS", "MT", "GO", "DF"];

    private static readonly Dictionary<string, int> IbgeUf = new()
    {
        ["RO"] = 11, ["AC"] = 12, ["AM"] = 13, ["RR"] = 14, ["PA"] = 15, ["AP"] = 16, ["TO"] = 17, ["MA"] = 21, ["PI"] = 22, ["CE"] = 23, ["RN"] = 24, ["PB"] = 25, ["PE"] = 26,
        ["AL"] = 27, ["SE"] = 28, ["BA"] = 29, ["MG"] = 31, ["ES"] = 32, ["RJ"] = 33, ["SP"] = 35, ["PR"] = 41, ["SC"] = 42, ["RS"] = 43, ["MS"] = 50, ["MT"] = 51, ["GO"] = 52, ["DF"] = 53,
    };

    private List<FiscalSeries> _series = [];
    private List<AutoIssueRule> _autoIssue = [];

    private FiscalConfig()
    {
    }

    private FiscalConfig(Guid tenantId, Guid establishmentKey)
        : base(Ids.New(), tenantId) => EstablishmentKey = establishmentKey;

    /// <summary>Unidade (Guid.Empty = matriz/empresa toda).</summary>
    public Guid EstablishmentKey { get; private set; }

    public TaxRegime Regime { get; private set; }

    public FiscalEnvironment Environment { get; private set; } = FiscalEnvironment.Homologation;

    public string Provider { get; private set; } = "simulated";

    public string StateCode { get; private set; } = "SP";

    public string? StateRegistration { get; private set; }

    public string? MunicipalRegistration { get; private set; }

    public string? MunicipalServiceCode { get; private set; }

    /// <summary>Certificado A1 fica no provedor; aqui só a validade e o titular para o alerta (F6-BE-10).</summary>
    public DateTimeOffset? CertificateExpiresAt { get; private set; }

    public string? CertificateSubject { get; private set; }

    /// <summary>Id do CSC (NFC-e). O token não é guardado aqui: vai direto para o provedor (só os 4 últimos para conferência).</summary>
    public string? CscId { get; private set; }

    public string? CscTokenLast4 { get; private set; }

    public string? AccountantEmail { get; private set; }

    /// <summary>Simulação de SEFAZ fora do ar para testar a contingência da NFC-e (só homologação).</summary>
    public bool SimulateSefazOutage { get; private set; }

    public DateTimeOffset? CertificateAlertSentAt { get; private set; }

    /// <summary>Último mês (AAAA-MM) enviado automaticamente ao contador (F6-BE-08).</summary>
    public string? AccountantMonthSent { get; private set; }

    public IReadOnlyList<FiscalSeries> Series => _series;

    public IReadOnlyList<AutoIssueRule> AutoIssue => _autoIssue;

    public static FiscalConfig CreateDefault(Guid tenantId, Guid establishmentKey) => new(tenantId, establishmentKey)
    {
        _series = [new(FiscalDocumentType.Nfce, 1, 1), new(FiscalDocumentType.Nfe, 1, 1), new(FiscalDocumentType.Nfse, 1, 1)],
        _autoIssue = [new("Pos", FiscalDocumentType.Nfce), new("Menu", FiscalDocumentType.Nfce)],
    };

    public Result Update(
        TaxRegime regime,
        string stateCode,
        string? stateRegistration,
        string? municipalRegistration,
        string? municipalServiceCode,
        DateTimeOffset? certificateExpiresAt,
        string? certificateSubject,
        string? cscId,
        string? cscToken,
        string? accountantEmail,
        bool simulateOutage,
        IEnumerable<FiscalSeries> series,
        IEnumerable<AutoIssueRule> autoIssue)
    {
        var uf = (stateCode ?? string.Empty).Trim().ToUpperInvariant();
        if (!IbgeUf.ContainsKey(uf))
        {
            return FiscalErrors.InvalidState;
        }

        var list = series.ToList();
        if (list.Any(s => s.Series is < 1 or > 999 || s.NextNumber is < 1 or > 999_999_999) || list.GroupBy(s => s.Type).Any(g => g.Count() > 1))
        {
            return FiscalErrors.InvalidSeries;
        }

        // Número só anda para frente: voltar a numeração duplicaria notas (rejeição 539 na SEFAZ).
        foreach (var s in list)
        {
            var current = _series.FirstOrDefault(x => x.Type == s.Type);
            if (current is not null && current.Series == s.Series && s.NextNumber < current.NextNumber)
            {
                return FiscalErrors.NumberBackwards;
            }
        }

        var cleanToken = string.IsNullOrWhiteSpace(cscToken) ? null : cscToken.Trim();
        if (!string.IsNullOrWhiteSpace(cscId) && cscId.Trim().Length > 6)
        {
            return FiscalErrors.InvalidCsc;
        }

        Regime = regime;
        StateCode = uf;
        StateRegistration = Clean(stateRegistration);
        MunicipalRegistration = Clean(municipalRegistration);
        MunicipalServiceCode = Clean(municipalServiceCode);
        if (certificateExpiresAt != CertificateExpiresAt)
        {
            CertificateAlertSentAt = null;
        }

        CertificateExpiresAt = certificateExpiresAt?.ToUniversalTime();
        CertificateSubject = Clean(certificateSubject);
        CscId = Clean(cscId);
        if (cleanToken is not null)
        {
            CscTokenLast4 = cleanToken.Length <= 4 ? cleanToken : cleanToken[^4..];
        }

        AccountantEmail = Clean(accountantEmail);
        SimulateSefazOutage = simulateOutage;
        foreach (var type in Enum.GetValues<FiscalDocumentType>())
        {
            if (list.All(s => s.Type != type) && _series.FirstOrDefault(s => s.Type == type) is { } keep)
            {
                list.Add(keep);
            }
        }

        _series = list;
        _autoIssue = autoIssue.DistinctBy(a => a.Channel.ToLowerInvariant()).ToList();
        return Result.Success();
    }

    /// <summary>RN-FIS-07: produção só com checklist completo — e o provedor desta fase não tem produção.</summary>
    public Result SwitchEnvironment(FiscalEnvironment target, bool providerSupportsProduction, bool hasAuthorizedHomologation, DateTimeOffset now)
    {
        if (target == FiscalEnvironment.Homologation)
        {
            Environment = FiscalEnvironment.Homologation;
            return Result.Success();
        }

        var missing = ProductionChecklist(hasAuthorizedHomologation, now);
        if (missing.Count > 0)
        {
            return FiscalErrors.ChecklistIncomplete(missing);
        }

        if (!providerSupportsProduction)
        {
            return FiscalErrors.ProductionUnavailable;
        }

        Environment = FiscalEnvironment.Production;
        return Result.Success();
    }

    public IReadOnlyList<string> ProductionChecklist(bool hasAuthorizedHomologation, DateTimeOffset now)
    {
        var missing = new List<string>();
        if (CertificateExpiresAt is null || CertificateExpiresAt <= now)
        {
            missing.Add("certificate");
        }

        if (string.IsNullOrWhiteSpace(CscId) || CscTokenLast4 is null)
        {
            missing.Add("csc");
        }

        if (string.IsNullOrWhiteSpace(StateRegistration))
        {
            missing.Add("state_registration");
        }

        if (!hasAuthorizedHomologation)
        {
            missing.Add("homologation_test");
        }

        return missing;
    }

    /// <summary>Reserva o próximo número da série (chamado com a linha bloqueada — FOR UPDATE).</summary>
    public (int Series, long Number) TakeNumber(FiscalDocumentType type)
    {
        var current = _series.FirstOrDefault(s => s.Type == type) ?? new FiscalSeries(type, 1, 1);
        _series = _series.Where(s => s.Type != type).Append(current with { NextNumber = current.NextNumber + 1 }).ToList();
        return (current.Series, current.NextNumber);
    }

    public FiscalDocumentType? AutoIssueFor(string channel) =>
        _autoIssue.FirstOrDefault(a => string.Equals(a.Channel, channel, StringComparison.OrdinalIgnoreCase))?.Type;

    public int UfCode => IbgeUf[StateCode];

    /// <summary>F6-BE-10: certificado vence em até 30 dias (ou já venceu).</summary>
    public int? CertificateDaysLeft(DateTimeOffset now) =>
        CertificateExpiresAt is { } at ? (int)Math.Floor((at - now).TotalDays) : null;

    public bool NeedsCertificateAlert(DateTimeOffset now) =>
        CertificateDaysLeft(now) is { } days && days <= 30 && (CertificateAlertSentAt is null || now - CertificateAlertSentAt > TimeSpan.FromDays(7));

    public void MarkCertificateAlerted(DateTimeOffset now) => CertificateAlertSentAt = now;

    public void MarkAccountantMonthSent(string month) => AccountantMonthSent = month;

    private static string? Clean(string? v) => string.IsNullOrWhiteSpace(v) ? null : v.Trim();
}

// ============================================================
// Motor de regras tributárias versionado por vigência (F6-BE-03)
// ============================================================

public enum TaxOperation
{
    /// <summary>Venda de mercadoria dentro do estado (CFOP 5xxx).</summary>
    SaleInState = 0,

    /// <summary>Venda para outro estado (CFOP 6xxx).</summary>
    SaleOutOfState = 1,

    /// <summary>Prestação de serviço (ISS / NFS-e).</summary>
    Service = 2,
}

public sealed record TaxRates(decimal Icms, decimal Pis, decimal Cofins, decimal Iss, decimal Cbs, decimal Ibs, decimal Is);

public sealed class TaxRule : AggregateRoot<Guid>
{
    private TaxRule()
    {
    }

    private TaxRule(Guid tenantId)
        : base(Ids.New(), tenantId)
    {
    }

    public string Name { get; private set; } = string.Empty;

    public TaxOperation Operation { get; private set; }

    /// <summary>Prefixo do NCM (vazio = qualquer). Regra mais específica (prefixo maior) vence.</summary>
    public string? NcmPrefix { get; private set; }

    public TaxRegime? Regime { get; private set; }

    public DateOnly ValidFrom { get; private set; }

    public DateOnly? ValidUntil { get; private set; }

    public string Cfop { get; private set; } = string.Empty;

    /// <summary>CSOSN (Simples) ou CST do ICMS.</summary>
    public string TaxCode { get; private set; } = string.Empty;

    public string PisCofinsCst { get; private set; } = "49";

    public decimal IcmsRate { get; private set; }

    public decimal PisRate { get; private set; }

    public decimal CofinsRate { get; private set; }

    public decimal IssRate { get; private set; }

    /// <summary>Reforma tributária (RN-FIS-06): CBS, IBS e Imposto Seletivo, com vigência própria.</summary>
    public decimal CbsRate { get; private set; }

    public decimal IbsRate { get; private set; }

    public decimal IsRate { get; private set; }

    public bool IsPreset { get; private set; }

    public static Result<TaxRule> Create(Guid tenantId, TaxRuleData d, bool preset = false)
    {
        var rule = new TaxRule(tenantId) { IsPreset = preset };
        var result = rule.Update(d);
        return result.IsFailure ? result.Error : rule;
    }

    public Result Update(TaxRuleData d)
    {
        var ncm = new string((d.NcmPrefix ?? string.Empty).Where(char.IsDigit).ToArray());
        var cfop = new string((d.Cfop ?? string.Empty).Where(char.IsDigit).ToArray());
        if (string.IsNullOrWhiteSpace(d.Name) || d.Name.Trim().Length > 80)
        {
            return FiscalErrors.InvalidRule("Informe o nome da regra.");
        }

        if (ncm.Length > 8)
        {
            return FiscalErrors.InvalidRule("O NCM tem 8 dígitos.");
        }

        if (d.Operation != TaxOperation.Service && (cfop.Length != 4 || cfop[0] is not ('5' or '6' or '7')))
        {
            return FiscalErrors.InvalidRule("CFOP de saída deve ter 4 dígitos e começar com 5, 6 ou 7.");
        }

        if (d.Operation == TaxOperation.SaleInState && cfop.StartsWith('6') || d.Operation == TaxOperation.SaleOutOfState && cfop.StartsWith('5'))
        {
            return FiscalErrors.InvalidRule("CFOP não combina com a operação (5 = dentro do estado, 6 = outro estado).");
        }

        var rates = new[] { d.Rates.Icms, d.Rates.Pis, d.Rates.Cofins, d.Rates.Iss, d.Rates.Cbs, d.Rates.Ibs, d.Rates.Is };
        if (rates.Any(r => r is < 0 or > 100) || (d.ValidUntil is { } until && until < d.ValidFrom))
        {
            return FiscalErrors.InvalidRule("Alíquotas entre 0 e 100% e vigência com fim depois do início.");
        }

        Name = d.Name.Trim();
        Operation = d.Operation;
        NcmPrefix = ncm.Length == 0 ? null : ncm;
        Regime = d.Regime;
        ValidFrom = d.ValidFrom;
        ValidUntil = d.ValidUntil;
        Cfop = d.Operation == TaxOperation.Service ? (cfop.Length == 4 ? cfop : "5933") : cfop;
        TaxCode = (d.TaxCode ?? string.Empty).Trim();
        PisCofinsCst = string.IsNullOrWhiteSpace(d.PisCofinsCst) ? "49" : d.PisCofinsCst.Trim();
        IcmsRate = d.Rates.Icms;
        PisRate = d.Rates.Pis;
        CofinsRate = d.Rates.Cofins;
        IssRate = d.Rates.Iss;
        CbsRate = d.Rates.Cbs;
        IbsRate = d.Rates.Ibs;
        IsRate = d.Rates.Is;
        return Result.Success();
    }

    public bool AppliesTo(TaxOperation operation, string? ncm, TaxRegime regime, DateOnly date) =>
        Operation == operation &&
        (Regime is null || Regime == regime) &&
        ValidFrom <= date && (ValidUntil is null || ValidUntil >= date) &&
        (NcmPrefix is null || (ncm ?? string.Empty).StartsWith(NcmPrefix, StringComparison.Ordinal));

    public TaxRates Rates => new(IcmsRate, PisRate, CofinsRate, IssRate, CbsRate, IbsRate, IsRate);
}

public sealed record TaxRuleData(
    string Name,
    TaxOperation Operation,
    string? NcmPrefix,
    TaxRegime? Regime,
    DateOnly ValidFrom,
    DateOnly? ValidUntil,
    string? Cfop,
    string? TaxCode,
    string? PisCofinsCst,
    TaxRates Rates);

public sealed record TaxedLine(decimal Base, string Cfop, string TaxCode, string PisCofinsCst, decimal Icms, decimal Pis, decimal Cofins, decimal Iss, decimal Cbs, decimal Ibs, decimal Is, string RuleName)
{
    public decimal TotalTaxes => Icms + Pis + Cofins + Iss + Cbs + Ibs + Is;
}

/// <summary>
/// Cálculo dos tributos da linha: a regra vigente na data, do regime e com o NCM mais específico.
/// Valores arredondados por linha (2 casas, meio para cima).
/// </summary>
public static class TaxEngine
{
    public static TaxRule? Pick(IEnumerable<TaxRule> rules, TaxOperation operation, string? ncm, TaxRegime regime, DateOnly date) =>
        rules.Where(r => r.AppliesTo(operation, ncm, regime, date))
            .OrderByDescending(r => r.NcmPrefix?.Length ?? 0)
            .ThenByDescending(r => r.Regime is not null)
            .ThenByDescending(r => r.ValidFrom)
            .ThenBy(r => r.IsPreset)
            .FirstOrDefault();

    public static TaxedLine Apply(TaxRule rule, decimal baseValue)
    {
        static decimal V(decimal b, decimal rate) => decimal.Round(b * rate / 100m, 2, MidpointRounding.AwayFromZero);
        return new TaxedLine(baseValue, rule.Cfop, rule.TaxCode, rule.PisCofinsCst, V(baseValue, rule.IcmsRate), V(baseValue, rule.PisRate), V(baseValue, rule.CofinsRate),
            V(baseValue, rule.IssRate), V(baseValue, rule.CbsRate), V(baseValue, rule.IbsRate), V(baseValue, rule.IsRate), rule.Name);
    }

    /// <summary>
    /// Presets do Simples Nacional (CSOSN 102 sem crédito; PIS/COFINS no DAS) e o ano-teste 2026 da reforma
    /// (CBS 0,9% e IBS 0,1% destacados, compensáveis). Serviço: ISS 2% e CBS/IBS de teste.
    /// </summary>
    public static IReadOnlyList<TaxRuleData> SimplesPresets() =>
    [
        new("Simples — venda no estado", TaxOperation.SaleInState, null, TaxRegime.SimplesNacional, new DateOnly(2026, 1, 1), null, "5102", "102", "49", new TaxRates(0, 0, 0, 0, 0.9m, 0.1m, 0)),
        new("Simples — venda para outro estado", TaxOperation.SaleOutOfState, null, TaxRegime.SimplesNacional, new DateOnly(2026, 1, 1), null, "6102", "102", "49", new TaxRates(0, 0, 0, 0, 0.9m, 0.1m, 0)),
        new("Simples — serviço (ISS)", TaxOperation.Service, null, TaxRegime.SimplesNacional, new DateOnly(2026, 1, 1), null, "5933", "", "49", new TaxRates(0, 0, 0, 2m, 0.9m, 0.1m, 0)),
        new("Lucro Presumido — venda no estado", TaxOperation.SaleInState, null, TaxRegime.LucroPresumido, new DateOnly(2026, 1, 1), null, "5102", "00", "01", new TaxRates(18m, 0.65m, 3m, 0, 0.9m, 0.1m, 0)),
        new("Lucro Presumido — serviço (ISS)", TaxOperation.Service, null, TaxRegime.LucroPresumido, new DateOnly(2026, 1, 1), null, "5933", "", "01", new TaxRates(0, 0.65m, 3m, 5m, 0.9m, 0.1m, 0)),
    ];
}

// ============================================================
// Documento fiscal (F6-BE-04/05)
// ============================================================

public sealed record FiscalItem(int Index, Guid ItemId, string Code, string Name, string Ncm, string Cfop, string TaxCode, string Unit, decimal Quantity, decimal UnitPrice, decimal Discount, decimal Total, decimal Icms, decimal Pis, decimal Cofins, decimal Iss, decimal Cbs, decimal Ibs, decimal Is);

public sealed record FiscalRecipient(string? Name, string? Document, string? Email);

public sealed record CorrectionLetter(int Sequence, string Text, string Protocol, DateTimeOffset At);

public sealed class FiscalDocument : AggregateRoot<Guid>
{
    /// <summary>Prazo de cancelamento: NFC-e 30 min; NF-e 24 h; NFS-e (padrão municipal) 7 dias.</summary>
    public static TimeSpan CancelWindow(FiscalDocumentType type) => type switch
    {
        FiscalDocumentType.Nfce => TimeSpan.FromMinutes(30),
        FiscalDocumentType.Nfe => TimeSpan.FromHours(24),
        _ => TimeSpan.FromDays(7),
    };

    public static readonly TimeSpan CorrectionWindow = TimeSpan.FromDays(30);

    public const int MaxCorrections = 20;

    private List<FiscalItem> _items = [];
    private List<CorrectionLetter> _corrections = [];

    private FiscalDocument()
    {
    }

    private FiscalDocument(Guid tenantId)
        : base(Ids.New(), tenantId)
    {
    }

    public FiscalDocumentType Type { get; private set; }

    public FiscalDocumentStatus Status { get; private set; }

    public FiscalEnvironment Environment { get; private set; }

    public Guid? EstablishmentId { get; private set; }

    public Guid? OrderId { get; private set; }

    public long? OrderNumber { get; private set; }

    public int Series { get; private set; }

    public long Number { get; private set; }

    /// <summary>Chave de acesso de 44 dígitos (NF-e/NFC-e) ou código de verificação (NFS-e).</summary>
    public string AccessKey { get; private set; } = string.Empty;

    public FiscalRecipient Recipient { get; private set; } = new(null, null, null);

    public decimal ProductsTotal { get; private set; }

    public decimal ServicesTotal { get; private set; }

    public decimal Discount { get; private set; }

    public decimal Freight { get; private set; }

    public decimal Total { get; private set; }

    public decimal TaxesTotal { get; private set; }

    public string? Protocol { get; private set; }

    public string? RejectionCode { get; private set; }

    public string? RejectionMessage { get; private set; }

    public string? SuggestedAction { get; private set; }

    public string? Xml { get; private set; }

    public bool Contingency { get; private set; }

    public string? ContingencyReason { get; private set; }

    public DateTimeOffset IssuedAt { get; private set; }

    public DateTimeOffset? AuthorizedAt { get; private set; }

    public DateTimeOffset? CanceledAt { get; private set; }

    public string? CancelReason { get; private set; }

    /// <summary>Documento que este complementa na venda mista (NF-e de produtos + NFS-e de serviços).</summary>
    public Guid? RelatedDocumentId { get; private set; }

    public IReadOnlyList<FiscalItem> Items => _items;

    public IReadOnlyList<CorrectionLetter> Corrections => _corrections;

    public static FiscalDocument Create(
        Guid tenantId,
        FiscalDocumentType type,
        FiscalEnvironment environment,
        Guid? establishmentId,
        Guid? orderId,
        long? orderNumber,
        int series,
        long number,
        FiscalRecipient recipient,
        IEnumerable<FiscalItem> items,
        decimal discount,
        decimal freight,
        DateTimeOffset now)
    {
        var list = items.ToList();
        var doc = new FiscalDocument(tenantId)
        {
            Type = type,
            Status = FiscalDocumentStatus.Processing,
            Environment = environment,
            EstablishmentId = establishmentId,
            OrderId = orderId,
            OrderNumber = orderNumber,
            Series = series,
            Number = number,
            Recipient = recipient,
            _items = list,
            Discount = discount,
            Freight = type == FiscalDocumentType.Nfse ? 0m : freight,
            IssuedAt = now,
        };
        doc.ProductsTotal = type == FiscalDocumentType.Nfse ? 0m : list.Sum(i => i.Total);
        doc.ServicesTotal = type == FiscalDocumentType.Nfse ? list.Sum(i => i.Total) : 0m;
        doc.Total = doc.ProductsTotal + doc.ServicesTotal + doc.Freight;
        doc.TaxesTotal = list.Sum(i => i.Icms + i.Pis + i.Cofins + i.Iss + i.Cbs + i.Ibs + i.Is);
        return doc;
    }

    public void SetAccessKey(string key) => AccessKey = key;

    public void LinkRelated(Guid documentId) => RelatedDocumentId = documentId;

    public Result Authorize(string protocol, string xml, DateTimeOffset now)
    {
        if (Status is not (FiscalDocumentStatus.Processing or FiscalDocumentStatus.Contingency))
        {
            return FiscalErrors.InvalidTransition;
        }

        Status = FiscalDocumentStatus.Authorized;
        Protocol = protocol;
        Xml = xml;
        AuthorizedAt = now;
        RejectionCode = null;
        RejectionMessage = null;
        SuggestedAction = null;
        return Result.Success();
    }

    public void Reject(string code, string message, string? action, string? xml)
    {
        Status = FiscalDocumentStatus.Rejected;
        RejectionCode = code;
        RejectionMessage = message;
        SuggestedAction = action;
        Xml = xml;
    }

    /// <summary>F6-BE-09: NFC-e emitida offline (tpEmis 9) quando a SEFAZ está fora; transmitida depois.</summary>
    public void EnterContingency(string reason, string xml)
    {
        Status = FiscalDocumentStatus.Contingency;
        Contingency = true;
        ContingencyReason = reason;
        Xml = xml;
    }

    /// <summary>Reenviar nota rejeitada depois de corrigir o cadastro (mesmo número).</summary>
    public Result Retry(IEnumerable<FiscalItem> items, FiscalRecipient recipient)
    {
        if (Status != FiscalDocumentStatus.Rejected)
        {
            return FiscalErrors.InvalidTransition;
        }

        _items = items.ToList();
        Recipient = recipient;
        TaxesTotal = _items.Sum(i => i.Icms + i.Pis + i.Cofins + i.Iss + i.Cbs + i.Ibs + i.Is);
        Status = FiscalDocumentStatus.Processing;
        return Result.Success();
    }

    /// <summary>CA-FIS-02: cancelar só autorizada e dentro do prazo; fora dele, orientar nota de devolução.</summary>
    public Result CanCancel(DateTimeOffset now)
    {
        if (Status != FiscalDocumentStatus.Authorized)
        {
            return FiscalErrors.InvalidTransition;
        }

        return now - (AuthorizedAt ?? IssuedAt) > CancelWindow(Type) ? FiscalErrors.CancelWindowExpired(Type) : Result.Success();
    }

    public Result Cancel(string reason, string protocol, DateTimeOffset now)
    {
        var allowed = CanCancel(now);
        if (allowed.IsFailure)
        {
            return allowed;
        }

        var clean = (reason ?? string.Empty).Trim();
        if (clean.Length is < 15 or > 255)
        {
            return FiscalErrors.JustificationLength;
        }

        Status = FiscalDocumentStatus.Canceled;
        CancelReason = clean;
        CanceledAt = now;
        Protocol = $"{Protocol} / canc. {protocol}";
        return Result.Success();
    }

    public Result CanCorrect(string text, DateTimeOffset now)
    {
        if (Type != FiscalDocumentType.Nfe)
        {
            return FiscalErrors.CorrectionOnlyNfe;
        }

        if (Status != FiscalDocumentStatus.Authorized)
        {
            return FiscalErrors.InvalidTransition;
        }

        if (now - (AuthorizedAt ?? IssuedAt) > CorrectionWindow || _corrections.Count >= MaxCorrections)
        {
            return FiscalErrors.CorrectionLimit;
        }

        var clean = (text ?? string.Empty).Trim();
        return clean.Length is < 15 or > 1000 ? FiscalErrors.CorrectionLength : Result.Success();
    }

    /// <summary>CC-e: a última carta substitui as anteriores (sequência crescente).</summary>
    public Result AddCorrection(string text, string protocol, DateTimeOffset now)
    {
        var allowed = CanCorrect(text, now);
        if (allowed.IsFailure)
        {
            return allowed;
        }

        _corrections.Add(new CorrectionLetter(_corrections.Count + 1, text.Trim(), protocol, now));
        return Result.Success();
    }
}

/// <summary>Inutilização de faixa de numeração não usada (F6-BE-05).</summary>
public sealed class NumberDisablement : AggregateRoot<Guid>
{
    private NumberDisablement()
    {
    }

    private NumberDisablement(Guid tenantId)
        : base(Ids.New(), tenantId)
    {
    }

    public FiscalDocumentType Type { get; private set; }

    public int Series { get; private set; }

    public long FromNumber { get; private set; }

    public long ToNumber { get; private set; }

    public string Reason { get; private set; } = string.Empty;

    public string Protocol { get; private set; } = string.Empty;

    public DateTimeOffset At { get; private set; }

    public static Result<NumberDisablement> Create(Guid tenantId, FiscalDocumentType type, int series, long from, long to, string reason, string protocol, DateTimeOffset now)
    {
        var clean = (reason ?? string.Empty).Trim();
        if (type == FiscalDocumentType.Nfse)
        {
            return FiscalErrors.DisableNotForNfse;
        }

        if (from < 1 || to < from || to - from > 10_000)
        {
            return FiscalErrors.InvalidRange;
        }

        if (clean.Length is < 15 or > 255)
        {
            return FiscalErrors.JustificationLength;
        }

        return new NumberDisablement(tenantId) { Type = type, Series = series, FromNumber = from, ToNumber = to, Reason = clean, Protocol = protocol, At = now };
    }
}

/// <summary>Chave de acesso NF-e/NFC-e (44 dígitos, dígito verificador módulo 11).</summary>
public static class AccessKeys
{
    public static string Build(int ufCode, DateTimeOffset issuedAt, string cnpj, FiscalDocumentType model, int series, long number, bool contingency, int randomCode)
    {
        var doc = new string((cnpj ?? string.Empty).Where(char.IsDigit).ToArray()).PadLeft(14, '0')[^14..];
        var body = $"{ufCode:00}{issuedAt:yyMM}{doc}{(int)model:00}{series:000}{number:000000000}{(contingency ? 9 : 1)}{randomCode % 100_000_000:00000000}";
        return body + CheckDigit(body);
    }

    public static int CheckDigit(string body43)
    {
        var sum = 0;
        var weight = 2;
        for (var i = body43.Length - 1; i >= 0; i--)
        {
            sum += (body43[i] - '0') * weight;
            weight = weight == 9 ? 2 : weight + 1;
        }

        var rest = sum % 11;
        return rest < 2 ? 0 : 11 - rest;
    }

    public static bool IsValid(string key) =>
        key.Length == 44 && key.All(char.IsDigit) && CheckDigit(key[..43]) == key[43] - '0';
}

public static class FiscalErrors
{
    public static readonly Error InvalidState = Error.Validation("fiscal.invalid_state", "UF inválida.");
    public static readonly Error InvalidSeries = Error.Validation("fiscal.invalid_series", "Série de 1 a 999 e próximo número de 1 a 999.999.999, uma por tipo de nota.");
    public static readonly Error NumberBackwards = Error.Validation("fiscal.number_backwards", "A numeração não pode voltar: isso duplicaria notas já emitidas. Use outra série ou inutilize a faixa.");
    public static readonly Error InvalidCsc = Error.Validation("fiscal.invalid_csc", "O id do CSC tem até 6 dígitos.");
    public static readonly Error ProductionUnavailable = Error.Validation("fiscal.production_unavailable", "Produção indisponível: o provedor fiscal configurado é o simulado (só homologação). Contrate e configure o provedor real antes.");
    public static readonly Error InvalidTransition = Error.Conflict("fiscal.invalid_transition", "A nota não está na situação certa para essa ação.");
    public static readonly Error JustificationLength = Error.Validation("fiscal.justification_length", "A justificativa precisa ter de 15 a 255 caracteres.");
    public static readonly Error CorrectionOnlyNfe = Error.Validation("fiscal.correction_only_nfe", "Carta de correção só existe para NF-e.");
    public static readonly Error CorrectionLimit = Error.Validation("fiscal.correction_limit", "Carta de correção só até 30 dias da autorização e no máximo 20 por nota.");
    public static readonly Error CorrectionLength = Error.Validation("fiscal.correction_length", "O texto da correção precisa ter de 15 a 1000 caracteres. Não é possível corrigir valores, impostos, CNPJ/CPF ou data.");
    public static readonly Error DisableNotForNfse = Error.Validation("fiscal.disable_not_for_nfse", "Inutilização vale só para NF-e e NFC-e.");
    public static readonly Error InvalidRange = Error.Validation("fiscal.invalid_range", "Faixa de numeração inválida (até 10.000 números).");
    public static readonly Error NumbersInUse = Error.Conflict("fiscal.numbers_in_use", "Há notas emitidas nessa faixa: só números nunca usados podem ser inutilizados.");
    public static readonly Error NotFound = Error.NotFound("fiscal.not_found", "Documento fiscal não encontrado.");
    public static readonly Error OrderNotFound = Error.NotFound("fiscal.order_not_found", "Pedido não encontrado ou ainda não finalizado.");
    public static readonly Error AlreadyIssued = Error.Conflict("fiscal.already_issued", "Este pedido já tem nota desse tipo emitida ou em processamento.");
    public static readonly Error NoItems = Error.Validation("fiscal.no_items", "Não há itens para essa nota (produtos vão em NF-e/NFC-e; serviços em NFS-e).");
    public static readonly Error NfeNeedsRecipient = Error.Validation("fiscal.nfe_needs_recipient", "NF-e precisa do CPF/CNPJ do destinatário. Para consumidor sem cadastro, emita NFC-e.");
    public static readonly Error NoRule = Error.Validation("fiscal.no_rule", "Nenhuma regra tributária vigente para a operação. Aplique os presets em Fiscal → Regras tributárias.");

    public static Error InvalidRule(string message) => Error.Validation("fiscal.invalid_rule", message);

    public static Error ChecklistIncomplete(IReadOnlyList<string> missing) =>
        Error.Validation("fiscal.checklist_incomplete", $"Antes de ir para produção, conclua: {string.Join(", ", missing)}.");

    public static Error CancelWindowExpired(FiscalDocumentType type) =>
        Error.Validation("fiscal.cancel_window_expired", type switch
        {
            FiscalDocumentType.Nfce => "Prazo de cancelamento da NFC-e (30 minutos) encerrado. Faça a devolução da venda e emita a nota de devolução (entrada) referenciando esta NFC-e.",
            FiscalDocumentType.Nfe => "Prazo de cancelamento da NF-e (24 horas) encerrado. Emita uma NF-e de devolução (CFOP 1202/2202) referenciando a chave desta nota, ou corrija dados com carta de correção.",
            _ => "Prazo de cancelamento da NFS-e encerrado. Solicite o cancelamento na prefeitura ou emita nota de serviço substituta.",
        });
}
