using System.Globalization;
using System.Security;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Mawi.Application;
using Mawi.Application.Abstractions;
using Mawi.Application.Messaging;
using Mawi.Application.Pagination;
using Mawi.Infrastructure;
using Mawi.Infrastructure.Outbox;
using Mawi.Infrastructure.Persistence;
using Mawi.Modules.Fiscal.Application;
using Mawi.Modules.Fiscal.Contracts;
using Mawi.Modules.Fiscal.Domain;
using Mawi.SharedKernel.Results;
using Mawi.SharedKernel.Time;
using Mawi.Web.Auth;
using Mawi.Web.Http;
using Mawi.Web.Modules;

namespace Mawi.Modules.Fiscal.Infrastructure;

public sealed class FiscalDbContext(DbContextOptions<FiscalDbContext> options, IServiceProvider services) : ModuleDbContext(options, services)
{
    public override string Schema => FiscalModuleInfo.Schema;

    public DbSet<FiscalConfig> Configs => Set<FiscalConfig>();

    public DbSet<TaxRule> Rules => Set<TaxRule>();

    public DbSet<FiscalDocument> Documents => Set<FiscalDocument>();

    public DbSet<NumberDisablement> Disablements => Set<NumberDisablement>();

    protected override void BeforeConfigurations(ModelBuilder modelBuilder)
    {
        modelBuilder.Ignore<FiscalSeries>();
        modelBuilder.Ignore<AutoIssueRule>();
        modelBuilder.Ignore<FiscalItem>();
        modelBuilder.Ignore<CorrectionLetter>();
        modelBuilder.Ignore<FiscalRecipient>();
        modelBuilder.Ignore<TaxRates>();
    }
}

internal sealed class FiscalConfigConfiguration : IEntityTypeConfiguration<FiscalConfig>
{
    public void Configure(EntityTypeBuilder<FiscalConfig> b)
    {
        b.ToTable("configs");
        b.HasKey(x => x.Id);
        b.Property(x => x.Regime).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Environment).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Provider).HasMaxLength(30);
        b.Property(x => x.StateCode).HasMaxLength(2);
        b.Property(x => x.StateRegistration).HasMaxLength(20);
        b.Property(x => x.MunicipalRegistration).HasMaxLength(20);
        b.Property(x => x.MunicipalServiceCode).HasMaxLength(20);
        b.Property(x => x.CertificateSubject).HasMaxLength(200);
        b.Property(x => x.CscId).HasMaxLength(6);
        b.Property(x => x.CscTokenLast4).HasMaxLength(4);
        b.Property(x => x.AccountantEmail).HasMaxLength(150);
        b.Ignore(x => x.Series);
        b.Ignore(x => x.AutoIssue);
        b.Ignore(x => x.UfCode);
        b.Property<List<FiscalSeries>>("_series").HasColumnName("series").HasJsonConversion();
        b.Property<List<AutoIssueRule>>("_autoIssue").HasColumnName("auto_issue").HasJsonConversion();
        b.HasIndex(x => new { x.TenantId, x.EstablishmentKey }).IsUnique();
    }
}

internal sealed class TaxRuleConfiguration : IEntityTypeConfiguration<TaxRule>
{
    public void Configure(EntityTypeBuilder<TaxRule> b)
    {
        b.ToTable("tax_rules");
        b.HasKey(x => x.Id);
        b.Property(x => x.Name).HasMaxLength(80);
        b.Property(x => x.Operation).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Regime).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.NcmPrefix).HasMaxLength(8);
        b.Property(x => x.Cfop).HasMaxLength(4);
        b.Property(x => x.TaxCode).HasMaxLength(4);
        b.Property(x => x.PisCofinsCst).HasMaxLength(2);
        foreach (var p in new[] { nameof(TaxRule.IcmsRate), nameof(TaxRule.PisRate), nameof(TaxRule.CofinsRate), nameof(TaxRule.IssRate), nameof(TaxRule.CbsRate), nameof(TaxRule.IbsRate), nameof(TaxRule.IsRate) })
        {
            b.Property(p).HasPrecision(7, 4);
        }

        b.Ignore(x => x.Rates);
    }
}

internal sealed class FiscalDocumentConfiguration : IEntityTypeConfiguration<FiscalDocument>
{
    public void Configure(EntityTypeBuilder<FiscalDocument> b)
    {
        b.ToTable("documents");
        b.HasKey(x => x.Id);
        b.Property(x => x.Type).HasConversion<string>().HasMaxLength(10);
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Environment).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.AccessKey).HasMaxLength(44);
        b.Property(x => x.Protocol).HasMaxLength(120);
        b.Property(x => x.RejectionCode).HasMaxLength(10);
        b.Property(x => x.RejectionMessage).HasMaxLength(500);
        b.Property(x => x.SuggestedAction).HasMaxLength(500);
        b.Property(x => x.ContingencyReason).HasMaxLength(200);
        b.Property(x => x.CancelReason).HasMaxLength(255);
        b.Property(x => x.Xml).HasColumnType("text");
        foreach (var p in new[] { nameof(FiscalDocument.ProductsTotal), nameof(FiscalDocument.ServicesTotal), nameof(FiscalDocument.Discount), nameof(FiscalDocument.Freight), nameof(FiscalDocument.Total), nameof(FiscalDocument.TaxesTotal) })
        {
            b.Property(p).HasPrecision(18, 2);
        }

        b.Property(x => x.Recipient).HasColumnName("recipient").HasJsonConversion();
        b.Ignore(x => x.Items);
        b.Ignore(x => x.Corrections);
        b.Property<List<FiscalItem>>("_items").HasColumnName("items").HasJsonConversion();
        b.Property<List<CorrectionLetter>>("_corrections").HasColumnName("corrections").HasJsonConversion();
        b.HasIndex(x => new { x.TenantId, x.Type, x.Series, x.Number }).IsUnique();
        b.HasIndex(x => new { x.TenantId, x.OrderId });
        b.HasIndex(x => new { x.TenantId, x.IssuedAt });
        b.HasIndex(x => new { x.TenantId, x.Status });
    }
}

internal sealed class NumberDisablementConfiguration : IEntityTypeConfiguration<NumberDisablement>
{
    public void Configure(EntityTypeBuilder<NumberDisablement> b)
    {
        b.ToTable("number_disablements");
        b.HasKey(x => x.Id);
        b.Property(x => x.Type).HasConversion<string>().HasMaxLength(10);
        b.Property(x => x.Reason).HasMaxLength(255);
        b.Property(x => x.Protocol).HasMaxLength(60);
    }
}

internal sealed class FiscalRepository(FiscalDbContext db, ITenantContext tenant) : IFiscalRepository
{
    public Task<FiscalConfig?> GetConfigAsync(Guid establishmentKey, CancellationToken cancellationToken) =>
        db.Configs.SingleOrDefaultAsync(c => c.EstablishmentKey == establishmentKey, cancellationToken);

    public async Task<FiscalConfig> LockConfigAsync(Guid establishmentKey, CancellationToken cancellationToken)
    {
        var tenantId = tenant.RequireTenantId();
        var existing = db.ChangeTracker.Entries<FiscalConfig>().FirstOrDefault(e => e.Entity.EstablishmentKey == establishmentKey)?.Entity;
        if (existing is null && !await db.Configs.AnyAsync(c => c.EstablishmentKey == establishmentKey, cancellationToken))
        {
            var config = FiscalConfig.CreateDefault(tenantId, establishmentKey);
            db.Configs.Add(config);
            await db.SaveChangesAsync(cancellationToken);
        }

        // SELECT ... FOR UPDATE (com xmin explícito): duas notas simultâneas nunca recebem o mesmo número.
        return await db.Configs
            .FromSqlInterpolated($"SELECT c.*, c.xmin FROM fiscal.configs c WHERE c.establishment_key = {establishmentKey} FOR UPDATE")
            .SingleAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<TaxRule>> ListRulesAsync(CancellationToken cancellationToken) => await db.Rules.ToListAsync(cancellationToken);

    public Task<TaxRule?> GetRuleAsync(Guid id, CancellationToken cancellationToken) => db.Rules.SingleOrDefaultAsync(r => r.Id == id, cancellationToken);

    public Task<FiscalDocument?> GetDocumentAsync(Guid id, CancellationToken cancellationToken) => db.Documents.SingleOrDefaultAsync(d => d.Id == id, cancellationToken);

    public async Task<IReadOnlyList<FiscalDocument>> ListByOrderAsync(Guid orderId, CancellationToken cancellationToken) =>
        await db.Documents.Where(d => d.OrderId == orderId).ToListAsync(cancellationToken);

    public async Task<PagedResult<FiscalDocument>> SearchAsync(FiscalDocumentFilter f, PageRequest page, CancellationToken cancellationToken)
    {
        var query = db.Documents.AsNoTracking().AsQueryable();
        if (Enum.TryParse<FiscalDocumentType>(f.Type, true, out var type))
        {
            query = query.Where(d => d.Type == type);
        }

        if (Enum.TryParse<FiscalDocumentStatus>(f.Status, true, out var status))
        {
            query = query.Where(d => d.Status == status);
        }

        if (f.From is { } from)
        {
            var u = from.ToUniversalTime();
            query = query.Where(d => d.IssuedAt >= u);
        }

        if (f.To is { } to)
        {
            var u = to.ToUniversalTime();
            query = query.Where(d => d.IssuedAt < u);
        }

        if (f.OrderId is { } orderId)
        {
            query = query.Where(d => d.OrderId == orderId);
        }

        if (!string.IsNullOrWhiteSpace(f.Q))
        {
            var q = f.Q.Trim();
            var digits = new string(q.Where(char.IsDigit).ToArray());
            query = long.TryParse(digits, out var n) && digits.Length <= 9
                ? query.Where(d => d.Number == n || d.OrderNumber == n)
                : query.Where(d => d.AccessKey.Contains(digits.Length > 0 ? digits : q));
        }

        var total = await query.LongCountAsync(cancellationToken);
        var items = await query.OrderByDescending(d => d.IssuedAt).Skip(page.Skip).Take(page.SafePageSize).ToListAsync(cancellationToken);
        return new PagedResult<FiscalDocument>(items, page.SafePage, page.SafePageSize, total);
    }

    public async Task<IReadOnlyList<FiscalDocument>> ListBetweenAsync(DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken cancellationToken)
    {
        var f = fromUtc.ToUniversalTime();
        var t = toUtc.ToUniversalTime();
        return await db.Documents.AsNoTracking().Where(d => d.IssuedAt >= f && d.IssuedAt < t).OrderBy(d => d.IssuedAt).ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<FiscalDocument>> ListContingencyAsync(CancellationToken cancellationToken) =>
        await db.Documents.Where(d => d.Status == FiscalDocumentStatus.Contingency).OrderBy(d => d.IssuedAt).Take(200).ToListAsync(cancellationToken);

    public Task<bool> HasAuthorizedAsync(FiscalEnvironment environment, CancellationToken cancellationToken) =>
        db.Documents.AnyAsync(d => d.Environment == environment && (d.Status == FiscalDocumentStatus.Authorized || d.Status == FiscalDocumentStatus.Canceled), cancellationToken);

    public Task<bool> NumbersUsedAsync(FiscalDocumentType type, int series, long from, long to, CancellationToken cancellationToken) =>
        db.Documents.AnyAsync(d => d.Type == type && d.Series == series && d.Number >= from && d.Number <= to, cancellationToken);

    public async Task<IReadOnlyList<NumberDisablement>> ListDisablementsAsync(CancellationToken cancellationToken) => await db.Disablements.ToListAsync(cancellationToken);

    public void Add<T>(T entity)
        where T : class => db.Add(entity);

    public void Remove<T>(T entity)
        where T : class => db.Remove(entity);

    public async Task<Result<T>> InTransactionAsync<T>(Func<Task<Result<T>>> work, CancellationToken cancellationToken)
    {
        if (db.Database.CurrentTransaction is not null)
        {
            return await work();
        }

        await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted, cancellationToken);
        var result = await work();
        if (result.IsSuccess)
        {
            await transaction.CommitAsync(cancellationToken);
        }
        else
        {
            await transaction.RollbackAsync(cancellationToken);
            db.ChangeTracker.Clear();
        }

        return result;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);
}

/// <summary>
/// Provedor fiscal SIMULADO (homologação, tpAmb = 2). Não fala com SEFAZ, prefeitura nem provedor comercial:
/// valida as regras mais comuns de rejeição, gera protocolo e XML de teste. Não tem produção.
/// </summary>
internal sealed class SimulatedFiscalProvider(IClock clock) : IFiscalProvider
{
    public string Code => "simulated";

    public bool SupportsProduction => false;

    private static string Protocol(string prefix) => $"{prefix}{RandomDigits(12)}";

    private static string RandomDigits(int length) => string.Concat(Enumerable.Range(0, length).Select(_ => System.Security.Cryptography.RandomNumberGenerator.GetInt32(0, 10)));

    public Task<FiscalProviderResult> SendAsync(FiscalSubmission submission, CancellationToken cancellationToken)
    {
        var d = submission.Document;
        if (d.Environment != FiscalEnvironment.Homologation)
        {
            return Task.FromResult(new FiscalProviderResult(ProviderOutcome.Rejected, null, "999", "Provedor simulado só emite em homologação.", null));
        }

        // SEFAZ fora do ar (simulação): NFC-e vai para contingência offline; NF-e espera (rejeição 108).
        if (submission.SefazOutage && !d.Contingency)
        {
            return Task.FromResult(d.Type == FiscalDocumentType.Nfce
                ? new FiscalProviderResult(ProviderOutcome.Contingency, null, null, "SEFAZ indisponível (simulação de contingência)", BuildXml(submission, null, contingency: true))
                : new FiscalProviderResult(ProviderOutcome.Rejected, null, "108", null, null));
        }

        if (submission.SefazOutage && d.Contingency)
        {
            return Task.FromResult(new FiscalProviderResult(ProviderOutcome.Contingency, null, null, "SEFAZ ainda indisponível", d.Xml));
        }

        if (d.Type != FiscalDocumentType.Nfse && d.Items.FirstOrDefault(i => i.Ncm.Length != 8 || i.Ncm == "00000000") is { } badNcm)
        {
            return Task.FromResult(new FiscalProviderResult(ProviderOutcome.Rejected, null, "778", badNcm.Name, BuildXml(submission, null, false)));
        }

        if (d.Recipient.Document is { } doc)
        {
            if (doc.Length == 11 && !ValidCpf(doc))
            {
                return Task.FromResult(new FiscalProviderResult(ProviderOutcome.Rejected, null, "237", null, null));
            }

            if (doc.Length == 14 && !ValidCnpj(doc))
            {
                return Task.FromResult(new FiscalProviderResult(ProviderOutcome.Rejected, null, "208", null, null));
            }
        }

        var protocol = Protocol(d.Type == FiscalDocumentType.Nfse ? "NFSE" : $"{submission.Issuer.State}");
        return Task.FromResult(new FiscalProviderResult(ProviderOutcome.Authorized, protocol, "100", "Autorizado o uso da NF-e", BuildXml(submission, protocol, d.Contingency)));
    }

    public Task<FiscalProviderResult> CancelAsync(FiscalDocument document, string reason, CancellationToken cancellationToken) =>
        Task.FromResult(new FiscalProviderResult(ProviderOutcome.Authorized, Protocol("CANC"), "135", "Evento registrado e vinculado a NF-e", null));

    public Task<FiscalProviderResult> CorrectAsync(FiscalDocument document, string text, int sequence, CancellationToken cancellationToken) =>
        Task.FromResult(new FiscalProviderResult(ProviderOutcome.Authorized, Protocol("CCE"), "135", "Evento registrado e vinculado a NF-e", null));

    public Task<FiscalProviderResult> DisableAsync(FiscalDocumentType type, int series, long from, long to, string reason, CancellationToken cancellationToken) =>
        Task.FromResult(new FiscalProviderResult(ProviderOutcome.Authorized, Protocol("INUT"), "102", "Inutilização de número homologado", null));

    private string BuildXml(FiscalSubmission s, string? protocol, bool contingency)
    {
        var d = s.Document;
        static string E(string? v) => SecurityElement.Escape(v ?? string.Empty);
        static string N(decimal v) => v.ToString("0.00", CultureInfo.InvariantCulture);
        var sb = new StringBuilder();
        sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\"?>");
        if (d.Type == FiscalDocumentType.Nfse)
        {
            sb.Append("<NFSe ambiente=\"homologacao\"><Numero>").Append(d.Number).Append("</Numero><CodigoVerificacao>").Append(E(d.AccessKey)).Append("</CodigoVerificacao>")
                .Append("<Prestador><CNPJ>").Append(E(s.Issuer.Document)).Append("</CNPJ><InscricaoMunicipal>").Append(E(s.Issuer.MunicipalRegistration)).Append("</InscricaoMunicipal></Prestador>")
                .Append("<Tomador><Documento>").Append(E(d.Recipient.Document)).Append("</Documento><Nome>").Append(E(d.Recipient.Name)).Append("</Nome></Tomador><Servicos>");
            foreach (var i in d.Items)
            {
                sb.Append("<Servico><Descricao>").Append(E(i.Name)).Append("</Descricao><CodigoTributacao>").Append(E(s.Issuer.MunicipalServiceCode)).Append("</CodigoTributacao><Valor>").Append(N(i.Total))
                    .Append("</Valor><ISS>").Append(N(i.Iss)).Append("</ISS><CBS>").Append(N(i.Cbs)).Append("</CBS><IBS>").Append(N(i.Ibs)).Append("</IBS></Servico>");
            }

            sb.Append("</Servicos><ValorTotal>").Append(N(d.Total)).Append("</ValorTotal>").Append(protocol is null ? string.Empty : $"<Protocolo>{E(protocol)}</Protocolo>").Append("</NFSe>");
            return sb.ToString();
        }

        var issued = d.IssuedAt.ToOffset(TimeSpan.FromHours(-3)).ToString("yyyy-MM-dd'T'HH:mm:sszzz", CultureInfo.InvariantCulture);
        sb.Append("<nfeProc versao=\"4.00\" xmlns=\"http://www.portalfiscal.inf.br/nfe\"><NFe><infNFe versao=\"4.00\" Id=\"NFe").Append(d.AccessKey).Append("\">")
            .Append("<ide><cUF>").Append(d.AccessKey[..2]).Append("</cUF><natOp>VENDA</natOp><mod>").Append((int)d.Type).Append("</mod><serie>").Append(d.Series).Append("</serie><nNF>").Append(d.Number)
            .Append("</nNF><dhEmi>").Append(issued).Append("</dhEmi><tpNF>1</tpNF><tpImp>").Append(d.Type == FiscalDocumentType.Nfce ? 4 : 1).Append("</tpImp><tpEmis>").Append(contingency ? 9 : 1)
            .Append("</tpEmis><cDV>").Append(d.AccessKey[^1]).Append("</cDV><tpAmb>2</tpAmb><finNFe>1</finNFe><indFinal>1</indFinal></ide>")
            .Append("<emit><CNPJ>").Append(E(s.Issuer.Document)).Append("</CNPJ><xNome>").Append(E(s.Issuer.Name)).Append("</xNome><IE>").Append(E(s.Issuer.StateRegistration)).Append("</IE><CRT>")
            .Append(s.Issuer.Regime is TaxRegime.SimplesNacional or TaxRegime.Mei ? 1 : 3).Append("</CRT></emit>");
        if (d.Recipient.Document is { } doc)
        {
            sb.Append("<dest>").Append(doc.Length == 14 ? "<CNPJ>" : "<CPF>").Append(E(doc)).Append(doc.Length == 14 ? "</CNPJ>" : "</CPF>")
                .Append("<xNome>NF-E EMITIDA EM AMBIENTE DE HOMOLOGACAO - SEM VALOR FISCAL</xNome></dest>");
        }

        foreach (var i in d.Items)
        {
            sb.Append("<det nItem=\"").Append(i.Index).Append("\"><prod><cProd>").Append(E(i.Code)).Append("</cProd><xProd>").Append(E(i.Name)).Append("</xProd><NCM>").Append(E(i.Ncm)).Append("</NCM><CFOP>")
                .Append(E(i.Cfop)).Append("</CFOP><uCom>").Append(E(i.Unit)).Append("</uCom><qCom>").Append(i.Quantity.ToString("0.0000", CultureInfo.InvariantCulture)).Append("</qCom><vUnCom>")
                .Append(i.UnitPrice.ToString("0.0000000000", CultureInfo.InvariantCulture)).Append("</vUnCom><vProd>").Append(N(i.Total + i.Discount)).Append("</vProd>")
                .Append(i.Discount > 0 ? $"<vDesc>{N(i.Discount)}</vDesc>" : string.Empty).Append("</prod><imposto><vTotTrib>").Append(N(i.Icms + i.Pis + i.Cofins + i.Cbs + i.Ibs + i.Is))
                .Append("</vTotTrib><ICMS><CSOSN>").Append(E(i.TaxCode)).Append("</CSOSN><vICMS>").Append(N(i.Icms)).Append("</vICMS></ICMS><PIS><vPIS>").Append(N(i.Pis)).Append("</vPIS></PIS><COFINS><vCOFINS>")
                .Append(N(i.Cofins)).Append("</vCOFINS></COFINS><IBSCBS><vCBS>").Append(N(i.Cbs)).Append("</vCBS><vIBS>").Append(N(i.Ibs)).Append("</vIBS></IBSCBS></imposto></det>");
        }

        sb.Append("<total><ICMSTot><vProd>").Append(N(d.ProductsTotal + d.Discount)).Append("</vProd><vFrete>").Append(N(d.Freight)).Append("</vFrete><vDesc>").Append(N(d.Discount))
            .Append("</vDesc><vNF>").Append(N(d.Total)).Append("</vNF><vTotTrib>").Append(N(d.TaxesTotal)).Append("</vTotTrib></ICMSTot></total>")
            .Append("<infAdic><infCpl>Documento emitido em ambiente de homologacao (provedor simulado MAWI)</infCpl></infAdic></infNFe></NFe>");
        if (protocol is not null)
        {
            sb.Append("<protNFe versao=\"4.00\"><infProt><tpAmb>2</tpAmb><chNFe>").Append(d.AccessKey).Append("</chNFe><dhRecbto>")
                .Append(clock.UtcNow.ToOffset(TimeSpan.FromHours(-3)).ToString("yyyy-MM-dd'T'HH:mm:sszzz", CultureInfo.InvariantCulture)).Append("</dhRecbto><nProt>")
                .Append(E(protocol)).Append("</nProt><cStat>100</cStat><xMotivo>Autorizado o uso da NF-e</xMotivo></infProt></protNFe>");
        }

        sb.Append("</nfeProc>");
        return sb.ToString();
    }

    internal static bool ValidCpf(string cpf)
    {
        if (cpf.Length != 11 || cpf.Distinct().Count() == 1)
        {
            return false;
        }

        int Digit(int length)
        {
            var sum = 0;
            for (var i = 0; i < length; i++)
            {
                sum += (cpf[i] - '0') * (length + 1 - i);
            }

            var rest = sum % 11;
            return rest < 2 ? 0 : 11 - rest;
        }

        return Digit(9) == cpf[9] - '0' && Digit(10) == cpf[10] - '0';
    }

    internal static bool ValidCnpj(string cnpj)
    {
        if (cnpj.Length != 14 || cnpj.Distinct().Count() == 1)
        {
            return false;
        }

        int Digit(int length)
        {
            int[] weights = length == 12 ? [5, 4, 3, 2, 9, 8, 7, 6, 5, 4, 3, 2] : [6, 5, 4, 3, 2, 9, 8, 7, 6, 5, 4, 3, 2];
            var sum = 0;
            for (var i = 0; i < length; i++)
            {
                sum += (cnpj[i] - '0') * weights[i];
            }

            var rest = sum % 11;
            return rest < 2 ? 0 : 11 - rest;
        }

        return Digit(12) == cnpj[12] - '0' && Digit(13) == cnpj[13] - '0';
    }
}

internal sealed class FiscalDesignFactory : IDesignTimeDbContextFactory<FiscalDbContext>
{
    public FiscalDbContext CreateDbContext(string[] args)
    {
        var services = new ServiceCollection().AddMawiInfrastructure().BuildServiceProvider();
        var options = new DbContextOptionsBuilder<FiscalDbContext>()
            .UseNpgsql("Host=localhost;Database=mawi", o => o.MigrationsHistoryTable("__ef_migrations_history", FiscalModuleInfo.Schema))
            .UseSnakeCaseNamingConvention()
            .Options;
        return new FiscalDbContext(options, services);
    }
}

public sealed class FiscalModule : IModule, IModuleMigrator
{
    public string Code => FiscalModuleInfo.Code;

    public bool IsCore => true;

    public void Register(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<FiscalDbContext>(FiscalModuleInfo.Schema, sp => sp.GetRequiredService<IOptions<DatabaseOptions>>().Value.ConnectionString);
        services.AddScoped<IFiscalRepository, FiscalRepository>();

        // Só o provedor simulado de homologação existe nesta fase (nada de SEFAZ de produção ou provedor pago).
        services.AddScoped<IFiscalProvider, SimulatedFiscalProvider>();
        services.AddScoped<FiscalIssuance>();
        services.AddScoped<FiscalTransmitter>();
        services.AddScoped<IFiscalService, FiscalService>();
        services.AddScoped<ITenantRoutine, CertificateCheckRoutine>();
        services.AddScoped<ITenantRoutine, AccountantMonthRoutine>();
        services.AddScoped<ITenantRoutine, ContingencyTransmitRoutine>();
        services.AddHandlersFromAssembly(typeof(IFiscalRepository).Assembly);
        if (configuration.GetValue("Outbox:Enabled", true))
        {
            services.AddSingleton<IHostedService, OutboxProcessor<FiscalDbContext>>();
        }
    }

    public async Task MigrateAsync(IServiceProvider services, CancellationToken cancellationToken) =>
        await services.GetRequiredService<FiscalDbContext>().Database.MigrateAsync(cancellationToken);

    private static IResult File(Result<FiscalFile> result, bool inline = false) =>
        result.IsFailure ? result.ToHttp() : inline
            ? Results.File(result.Value.Content, result.Value.ContentType)
            : Results.File(result.Value.Content, result.Value.ContentType, result.Value.FileName);

    public void MapEndpoints(IEndpointRouteBuilder api)
    {
        var g = api.MapGroup("/fiscal").WithTags("Fiscal");

        g.MapGet("/config", async (Guid? establishmentId, IDispatcher d, CancellationToken ct) => (await d.Send(new GetFiscalConfigQuery(establishmentId), ct)).ToHttp())
            .RequirePermission(FiscalPermissions.ConfigManage).Produces<FiscalConfigDto>().WithName("GetFiscalConfig");
        g.MapPut("/config", async (SaveFiscalConfigCommand body, IDispatcher d, CancellationToken ct) => (await d.Send(body, ct)).ToHttp())
            .RequirePermission(FiscalPermissions.ConfigManage).Produces<FiscalConfigDto>().ProducesValidationProblem().WithName("SaveFiscalConfig");
        g.MapPost("/config/environment", async (SwitchFiscalEnvironmentCommand body, IDispatcher d, CancellationToken ct) => (await d.Send(body, ct)).ToHttp())
            .RequirePermission(FiscalPermissions.ConfigManage).Produces<FiscalConfigDto>().ProducesValidationProblem().WithName("SwitchFiscalEnvironment");
        g.MapPost("/config/certificate-check", async (IDispatcher d, CancellationToken ct) => (await d.Send(new CheckCertificateExpiryCommand(), ct)).ToHttp())
            .RequirePermission(FiscalPermissions.ConfigManage).Produces<int?>().WithName("CheckFiscalCertificate");

        g.MapGet("/rules", async (IDispatcher d, CancellationToken ct) => (await d.Send(new ListTaxRulesQuery(), ct)).ToHttp())
            .RequirePermission(FiscalPermissions.RulesManage).Produces<IReadOnlyList<TaxRuleDto>>().WithName("ListTaxRules");
        g.MapPost("/rules", async (SaveTaxRuleCommand body, IDispatcher d, CancellationToken ct) => (await d.Send(body with { Id = null }, ct)).ToHttp())
            .RequirePermission(FiscalPermissions.RulesManage).Produces<TaxRuleDto>().ProducesValidationProblem().WithName("CreateTaxRule");
        g.MapPut("/rules/{id:guid}", async (Guid id, SaveTaxRuleCommand body, IDispatcher d, CancellationToken ct) => (await d.Send(body with { Id = id }, ct)).ToHttp())
            .RequirePermission(FiscalPermissions.RulesManage).Produces<TaxRuleDto>().ProducesValidationProblem().WithName("UpdateTaxRule");
        g.MapDelete("/rules/{id:guid}", async (Guid id, IDispatcher d, CancellationToken ct) => (await d.Send(new DeleteTaxRuleCommand(id), ct)).ToHttp())
            .RequirePermission(FiscalPermissions.RulesManage).Produces(StatusCodes.Status204NoContent).WithName("DeleteTaxRule");
        g.MapPost("/rules/presets", async (IDispatcher d, CancellationToken ct) => (await d.Send(new ApplyTaxPresetsCommand(), ct)).ToHttp())
            .RequirePermission(FiscalPermissions.RulesManage).Produces<IReadOnlyList<TaxRuleDto>>().WithName("ApplyTaxPresets");
        g.MapGet("/rules/simulate", async (string? ncm, string? operation, decimal? amount, IDispatcher d, CancellationToken ct) =>
                (await d.Send(new SimulateTaxesQuery(ncm, operation ?? nameof(TaxOperation.SaleInState), amount ?? 100m, null), ct)).ToHttp())
            .RequirePermission(CatalogItemsReadOrRules).Produces<TaxSimulationDto>().WithName("SimulateTaxes");

        g.MapGet("/documents", async (string? type, string? status, DateTimeOffset? from, DateTimeOffset? to, string? q, Guid? orderId, int? page, int? pageSize, IDispatcher d, CancellationToken ct) =>
                (await d.Send(new ListFiscalDocumentsQuery(new FiscalDocumentFilter(type, status, from, to, q, orderId), page ?? 1, pageSize ?? 25), ct)).ToHttp())
            .RequirePermission(FiscalPermissions.DocumentsRead).Produces<PagedResult<FiscalDocumentListItemDto>>().WithName("ListFiscalDocuments");
        g.MapGet("/documents/{id:guid}", async (Guid id, IDispatcher d, CancellationToken ct) => (await d.Send(new GetFiscalDocumentQuery(id), ct)).ToHttp())
            .RequirePermission(FiscalPermissions.DocumentsRead).Produces<FiscalDocumentDto>().ProducesProblem(StatusCodes.Status404NotFound).WithName("GetFiscalDocument");
        g.MapGet("/documents/{id:guid}/xml", async (Guid id, IDispatcher d, CancellationToken ct) => File(await d.Send(new GetFiscalXmlQuery(id), ct)))
            .RequirePermission(FiscalPermissions.DocumentsRead).Produces<string>(StatusCodes.Status200OK, "application/xml").WithName("GetFiscalDocumentXml");
        g.MapGet("/documents/{id:guid}/danfe", async (Guid id, IDispatcher d, CancellationToken ct) => File(await d.Send(new GetDanfeQuery(id), ct), inline: true))
            .RequirePermission(FiscalPermissions.DocumentsRead).Produces<string>(StatusCodes.Status200OK, "text/html").WithName("GetFiscalDocumentDanfe");
        g.MapGet("/orders/{orderId:guid}/documents", async (Guid orderId, IDispatcher d, CancellationToken ct) => (await d.Send(new ListOrderFiscalDocumentsQuery(orderId), ct)).ToHttp())
            .RequirePermission(FiscalPermissions.DocumentsRead).Produces<IReadOnlyList<FiscalDocumentDto>>().WithName("ListOrderFiscalDocuments");
        g.MapPost("/orders/{orderId:guid}/issue", async (Guid orderId, IssueFiscalRequest? body, IDispatcher d, CancellationToken ct) =>
                (await d.Send(new IssueFiscalDocumentCommand(orderId, body?.Type, body?.RecipientDocument, body?.RecipientName, body?.RecipientEmail), ct)).ToHttp())
            .RequirePermission(FiscalPermissions.DocumentsIssue).Produces<IReadOnlyList<FiscalDocumentDto>>().ProducesValidationProblem().WithName("IssueFiscalDocument");
        g.MapPost("/documents/{id:guid}/retry", async (Guid id, RetryFiscalRequest? body, IDispatcher d, CancellationToken ct) => (await d.Send(new RetryFiscalDocumentCommand(id, body?.RecipientDocument), ct)).ToHttp())
            .RequirePermission(FiscalPermissions.DocumentsIssue).Produces<FiscalDocumentDto>().ProducesValidationProblem().WithName("RetryFiscalDocument");
        g.MapPost("/documents/{id:guid}/cancel", async (Guid id, FiscalReasonRequest body, IDispatcher d, CancellationToken ct) => (await d.Send(new CancelFiscalDocumentCommand(id, body.Reason), ct)).ToHttp())
            .RequirePermission(FiscalPermissions.DocumentsCancel).Produces<FiscalDocumentDto>().ProducesValidationProblem().WithName("CancelFiscalDocument");
        g.MapPost("/documents/{id:guid}/correction", async (Guid id, FiscalCorrectionRequest body, IDispatcher d, CancellationToken ct) => (await d.Send(new CorrectFiscalDocumentCommand(id, body.Text), ct)).ToHttp())
            .RequirePermission(FiscalPermissions.DocumentsIssue).Produces<FiscalDocumentDto>().ProducesValidationProblem().WithName("CorrectFiscalDocument");
        g.MapPost("/documents/transmit-contingency", async (IDispatcher d, CancellationToken ct) => (await d.Send(new TransmitContingencyCommand(), ct)).ToHttp())
            .RequirePermission(FiscalPermissions.DocumentsIssue).Produces<int>().WithName("TransmitFiscalContingency");
        g.MapPost("/disablements", async (DisableNumbersCommand body, IDispatcher d, CancellationToken ct) => (await d.Send(body, ct)).ToHttp())
            .RequirePermission(FiscalPermissions.DocumentsCancel).Produces<NumberDisablementDto>().ProducesValidationProblem().WithName("DisableFiscalNumbers");
        g.MapGet("/disablements", async (IDispatcher d, CancellationToken ct) => (await d.Send(new ListDisablementsQuery(), ct)).ToHttp())
            .RequirePermission(FiscalPermissions.DocumentsRead).Produces<IReadOnlyList<NumberDisablementDto>>().WithName("ListFiscalDisablements");

        g.MapGet("/exports/{month}", async (string month, IDispatcher d, CancellationToken ct) => (await d.Send(new GetFiscalMonthSummaryQuery(month), ct)).ToHttp())
            .RequirePermission(FiscalPermissions.ExportsRead).Produces<FiscalMonthSummaryDto>().WithName("GetFiscalMonthSummary");
        g.MapGet("/exports/{month}/zip", async (string month, IDispatcher d, CancellationToken ct) => File(await d.Send(new ExportFiscalMonthQuery(month), ct)))
            .RequirePermission(FiscalPermissions.ExportsRead).Produces<byte[]>(StatusCodes.Status200OK, "application/zip").WithName("ExportFiscalMonth");
        g.MapPost("/exports/{month}/send", async (string month, IDispatcher d, CancellationToken ct) => (await d.Send(new SendFiscalMonthToAccountantCommand(month), ct)).ToHttp())
            .RequirePermission(FiscalPermissions.ConfigManage).Produces<FiscalMonthSummaryDto>().ProducesValidationProblem().WithName("SendFiscalMonthToAccountant");
    }

    /// <summary>A ajuda de NCM aparece no cadastro do item: basta poder editar o catálogo.</summary>
    private const string CatalogItemsReadOrRules = "catalog.items.write";
}

public sealed record IssueFiscalRequest(string? Type, string? RecipientDocument, string? RecipientName, string? RecipientEmail);

public sealed record RetryFiscalRequest(string? RecipientDocument);

public sealed record FiscalReasonRequest(string Reason);

public sealed record FiscalCorrectionRequest(string Text);
