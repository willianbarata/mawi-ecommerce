using Orbe.SharedKernel.Domain;
using Orbe.SharedKernel.Results;
using Orbe.SharedKernel.ValueObjects;

namespace Orbe.Modules.Storefront.Domain;

public enum StorefrontType
{
    Ecommerce,
    WhatsAppCatalog,
    Showcase
}

public enum StorefrontStatus
{
    Draft,
    Published,
    Maintenance
}

public enum BlockType
{
    BannerCarousel,
    FeaturedProducts,
    CategoryShowcase,
    ProductGrid,
    Text,
    Image,
    Testimonials,
    MapHours,
    Instagram,
    Faq,
    WhatsAppCta
}

public enum MenuLocation
{
    Header,
    Footer,
    MobileDrawer,
    QuickLinks
}

public enum BannerPosition
{
    Hero,
    TopBar,
    Middle,
    Popup
}

public enum PolicyType
{
    Privacy,
    TermsOfService,
    ReturnsAndRefunds,
    ShippingAndDelivery,
    PaymentMethods
}

/// <summary>
/// Configuração principal da vitrine/loja virtual do tenant (docs/30 §3).
/// </summary>
public sealed class Storefront : AggregateRoot<Guid>
{
    private Storefront()
    {
    }

    public Storefront(
        Guid tenantId,
        string name,
        string primaryDomain,
        StorefrontType type = StorefrontType.Ecommerce,
        Guid? establishmentId = null,
        string? customDomain = null,
        string defaultLanguage = "pt-BR",
        string currency = "BRL")
        : base(Ids.New(), tenantId)
    {
        Name = name.Trim();
        PrimaryDomain = NormalizeDomain(primaryDomain);
        Type = type;
        EstablishmentId = establishmentId;
        CustomDomain = string.IsNullOrWhiteSpace(customDomain) ? null : NormalizeDomain(customDomain);
        DefaultLanguage = string.IsNullOrWhiteSpace(defaultLanguage) ? "pt-BR" : defaultLanguage.Trim();
        Currency = string.IsNullOrWhiteSpace(currency) ? "BRL" : currency.Trim().ToUpperInvariant();
        Status = StorefrontStatus.Draft;
        IsPublished = false;
        CreatedAt = DateTimeOffset.UtcNow;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public Guid? EstablishmentId { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public string? Description { get; private set; }
    public StorefrontType Type { get; private set; } = StorefrontType.Ecommerce;
    public StorefrontStatus Status { get; private set; } = StorefrontStatus.Draft;
    public bool IsPublished { get; private set; }
    public string PrimaryDomain { get; private set; } = string.Empty;
    public string? CustomDomain { get; private set; }
    public string DefaultLanguage { get; private set; } = "pt-BR";
    public string Currency { get; private set; } = "BRL";

    // SEO
    public string? DefaultSeoTitle { get; private set; }
    public string? DefaultSeoDescription { get; private set; }

    // Marketing / Pixels
    public string? MetaPixelId { get; private set; }
    public string? GoogleAnalyticsId { get; private set; }
    public string? GoogleAdsId { get; private set; }
    public string? TikTokPixelId { get; private set; }

    // Contato e Catálogo
    public string? WhatsAppNumber { get; private set; }
    public string? MaintenanceMessage { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public void UpdateGeneral(
        string name,
        string? description,
        StorefrontType type,
        string primaryDomain,
        string? customDomain,
        Guid? establishmentId,
        string? whatsAppNumber)
    {
        Name = name.Trim();
        Description = description?.Trim();
        Type = type;
        PrimaryDomain = NormalizeDomain(primaryDomain);
        CustomDomain = string.IsNullOrWhiteSpace(customDomain) ? null : NormalizeDomain(customDomain);
        EstablishmentId = establishmentId;
        WhatsAppNumber = string.IsNullOrWhiteSpace(whatsAppNumber) ? null : whatsAppNumber.Trim();
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public void UpdateSeo(string? defaultSeoTitle, string? defaultSeoDescription)
    {
        DefaultSeoTitle = defaultSeoTitle?.Trim();
        DefaultSeoDescription = defaultSeoDescription?.Trim();
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public void UpdateMarketing(
        string? metaPixelId,
        string? googleAnalyticsId,
        string? googleAdsId,
        string? tikTokPixelId)
    {
        MetaPixelId = metaPixelId?.Trim();
        GoogleAnalyticsId = googleAnalyticsId?.Trim();
        GoogleAdsId = googleAdsId?.Trim();
        TikTokPixelId = tikTokPixelId?.Trim();
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public void Publish()
    {
        Status = StorefrontStatus.Published;
        IsPublished = true;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public void Unpublish()
    {
        Status = StorefrontStatus.Draft;
        IsPublished = false;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public void SetMaintenance(string? maintenanceMessage)
    {
        Status = StorefrontStatus.Maintenance;
        MaintenanceMessage = maintenanceMessage?.Trim();
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public static string NormalizeDomain(string domain)
    {
        var clean = domain.Trim().ToLowerInvariant();
        if (clean.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
            clean = clean[7..];
        else if (clean.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            clean = clean[8..];

        var slashIdx = clean.IndexOf('/');
        if (slashIdx >= 0)
            clean = clean[..slashIdx];

        var colonIdx = clean.IndexOf(':');
        if (colonIdx >= 0)
            clean = clean[..colonIdx];

        return clean;
    }
}

/// <summary>
/// Tema visual do storefront com design tokens (docs/30 §3).
/// </summary>
public sealed class StorefrontTheme : AggregateRoot<Guid>
{
    private StorefrontTheme()
    {
    }

    public StorefrontTheme(
        Guid tenantId,
        Guid storefrontId,
        string preset = "Modern",
        string primaryColor = "#0F172A",
        string secondaryColor = "#3B82F6",
        string accentColor = "#10B981",
        string backgroundColor = "#FFFFFF",
        string textColor = "#1E293B",
        string fontFamily = "Inter",
        string borderRadius = "8px",
        string cardStyle = "flat")
        : base(Ids.New(), tenantId)
    {
        StorefrontId = storefrontId;
        Preset = preset;
        PrimaryColor = primaryColor;
        SecondaryColor = secondaryColor;
        AccentColor = accentColor;
        BackgroundColor = backgroundColor;
        TextColor = textColor;
        FontFamily = fontFamily;
        BorderRadius = borderRadius;
        CardStyle = cardStyle;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public Guid StorefrontId { get; private set; }
    public string Preset { get; private set; } = "Modern";
    public string PrimaryColor { get; private set; } = "#0F172A";
    public string SecondaryColor { get; private set; } = "#3B82F6";
    public string AccentColor { get; private set; } = "#10B981";
    public string BackgroundColor { get; private set; } = "#FFFFFF";
    public string TextColor { get; private set; } = "#1E293B";
    public string FontFamily { get; private set; } = "Inter";
    public string BorderRadius { get; private set; } = "8px";
    public string CardStyle { get; private set; } = "flat";
    public string? LogoUrl { get; private set; }
    public string? FaviconUrl { get; private set; }
    public string? CustomCss { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public void Update(
        string preset,
        string primaryColor,
        string secondaryColor,
        string accentColor,
        string backgroundColor,
        string textColor,
        string fontFamily,
        string borderRadius,
        string cardStyle,
        string? logoUrl,
        string? faviconUrl,
        string? customCss)
    {
        Preset = preset.Trim();
        PrimaryColor = primaryColor.Trim();
        SecondaryColor = secondaryColor.Trim();
        AccentColor = accentColor.Trim();
        BackgroundColor = backgroundColor.Trim();
        TextColor = textColor.Trim();
        FontFamily = fontFamily.Trim();
        BorderRadius = borderRadius.Trim();
        CardStyle = cardStyle.Trim();
        LogoUrl = string.IsNullOrWhiteSpace(logoUrl) ? null : logoUrl.Trim();
        FaviconUrl = string.IsNullOrWhiteSpace(faviconUrl) ? null : faviconUrl.Trim();
        CustomCss = string.IsNullOrWhiteSpace(customCss) ? null : customCss.Trim();
        UpdatedAt = DateTimeOffset.UtcNow;
    }
}

/// <summary>
/// Página do storefront composta por blocos ordenados (docs/30 §3).
/// </summary>
public sealed class StorefrontPage : AggregateRoot<Guid>
{
    private readonly List<StorefrontBlock> _blocks = [];

    private StorefrontPage()
    {
    }

    public StorefrontPage(
        Guid tenantId,
        Guid storefrontId,
        string slug,
        string title,
        string? seoTitle = null,
        string? seoDescription = null,
        bool isPublished = true,
        bool isSystemPage = false)
        : base(Ids.New(), tenantId)
    {
        StorefrontId = storefrontId;
        Slug = NormalizeSlug(slug);
        Title = title.Trim();
        SeoTitle = seoTitle?.Trim();
        SeoDescription = seoDescription?.Trim();
        IsPublished = isPublished;
        IsSystemPage = isSystemPage;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public Guid StorefrontId { get; private set; }
    public string Slug { get; private set; } = string.Empty;
    public string Title { get; private set; } = string.Empty;
    public string? SeoTitle { get; private set; }
    public string? SeoDescription { get; private set; }
    public bool IsPublished { get; private set; } = true;
    public bool IsSystemPage { get; private set; }
    public IReadOnlyList<StorefrontBlock> Blocks => _blocks.AsReadOnly();
    public DateTimeOffset UpdatedAt { get; private set; }

    public void UpdateMetadata(string title, string? seoTitle, string? seoDescription, bool isPublished)
    {
        Title = title.Trim();
        SeoTitle = seoTitle?.Trim();
        SeoDescription = seoDescription?.Trim();
        IsPublished = isPublished;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public void SetBlocks(IEnumerable<StorefrontBlock> blocks)
    {
        _blocks.Clear();
        var order = 0;
        foreach (var block in blocks)
        {
            block.SetOrder(order++);
            _blocks.Add(block);
        }
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public static string NormalizeSlug(string slug)
    {
        var clean = slug.Trim().ToLowerInvariant().Trim('/');
        return string.IsNullOrWhiteSpace(clean) ? "home" : clean;
    }
}

/// <summary>
/// Bloco componente de uma página da vitrine (docs/30 §3).
/// </summary>
public sealed class StorefrontBlock : Entity<Guid>
{
    private StorefrontBlock()
    {
    }

    public StorefrontBlock(
        Guid pageId,
        BlockType type,
        string? title = null,
        string? subtitle = null,
        string settingsJson = "{}",
        int sortOrder = 0,
        bool isVisible = true)
        : base(Ids.New())
    {
        PageId = pageId;
        Type = type;
        Title = title?.Trim();
        Subtitle = subtitle?.Trim();
        SettingsJson = string.IsNullOrWhiteSpace(settingsJson) ? "{}" : settingsJson;
        SortOrder = sortOrder;
        IsVisible = isVisible;
    }

    public Guid PageId { get; private set; }
    public BlockType Type { get; private set; }
    public string? Title { get; private set; }
    public string? Subtitle { get; private set; }
    public string SettingsJson { get; private set; } = "{}";
    public int SortOrder { get; private set; }
    public bool IsVisible { get; private set; } = true;

    internal void SetOrder(int sortOrder)
    {
        SortOrder = sortOrder;
    }

    public void Update(string? title, string? subtitle, string settingsJson, bool isVisible)
    {
        Title = title?.Trim();
        Subtitle = subtitle?.Trim();
        SettingsJson = string.IsNullOrWhiteSpace(settingsJson) ? "{}" : settingsJson;
        IsVisible = isVisible;
    }
}

/// <summary>
/// Menu de navegação da vitrine (docs/30 §3).
/// </summary>
public sealed class StorefrontMenu : AggregateRoot<Guid>
{
    private StorefrontMenu()
    {
    }

    public StorefrontMenu(
        Guid tenantId,
        Guid storefrontId,
        MenuLocation location,
        string name,
        string itemsJson = "[]")
        : base(Ids.New(), tenantId)
    {
        StorefrontId = storefrontId;
        Location = location;
        Name = name.Trim();
        ItemsJson = string.IsNullOrWhiteSpace(itemsJson) ? "[]" : itemsJson;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public Guid StorefrontId { get; private set; }
    public MenuLocation Location { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public string ItemsJson { get; private set; } = "[]";
    public DateTimeOffset UpdatedAt { get; private set; }

    public void Update(string name, string itemsJson)
    {
        Name = name.Trim();
        ItemsJson = string.IsNullOrWhiteSpace(itemsJson) ? "[]" : itemsJson;
        UpdatedAt = DateTimeOffset.UtcNow;
    }
}

/// <summary>
/// Banner promocional ou institucional (docs/30 §3).
/// </summary>
public sealed class StorefrontBanner : AggregateRoot<Guid>
{
    private StorefrontBanner()
    {
    }

    public StorefrontBanner(
        Guid tenantId,
        Guid storefrontId,
        string title,
        string imageUrl,
        BannerPosition position = BannerPosition.Hero,
        string? subtitle = null,
        string? mobileImageUrl = null,
        string? linkUrl = null,
        string? buttonText = null,
        int sortOrder = 0,
        bool isActive = true,
        DateTimeOffset? startsAt = null,
        DateTimeOffset? endsAt = null)
        : base(Ids.New(), tenantId)
    {
        StorefrontId = storefrontId;
        Title = title.Trim();
        ImageUrl = imageUrl.Trim();
        Position = position;
        Subtitle = subtitle?.Trim();
        MobileImageUrl = mobileImageUrl?.Trim();
        LinkUrl = linkUrl?.Trim();
        ButtonText = buttonText?.Trim();
        SortOrder = sortOrder;
        IsActive = isActive;
        StartsAt = startsAt;
        EndsAt = endsAt;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public Guid StorefrontId { get; private set; }
    public string Title { get; private set; } = string.Empty;
    public string? Subtitle { get; private set; }
    public string ImageUrl { get; private set; } = string.Empty;
    public string? MobileImageUrl { get; private set; }
    public string? LinkUrl { get; private set; }
    public string? ButtonText { get; private set; }
    public BannerPosition Position { get; private set; } = BannerPosition.Hero;
    public int SortOrder { get; private set; }
    public bool IsActive { get; private set; } = true;
    public DateTimeOffset? StartsAt { get; private set; }
    public DateTimeOffset? EndsAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public void Update(
        string title,
        string? subtitle,
        string imageUrl,
        string? mobileImageUrl,
        string? linkUrl,
        string? buttonText,
        BannerPosition position,
        int sortOrder,
        bool isActive,
        DateTimeOffset? startsAt,
        DateTimeOffset? endsAt)
    {
        Title = title.Trim();
        Subtitle = subtitle?.Trim();
        ImageUrl = imageUrl.Trim();
        MobileImageUrl = mobileImageUrl?.Trim();
        LinkUrl = linkUrl?.Trim();
        ButtonText = buttonText?.Trim();
        Position = position;
        SortOrder = sortOrder;
        IsActive = isActive;
        StartsAt = startsAt;
        EndsAt = endsAt;
        UpdatedAt = DateTimeOffset.UtcNow;
    }
}

/// <summary>
/// Redirecionamento 301/302 para SEO (docs/30 §3).
/// </summary>
public sealed class StorefrontRedirect : AggregateRoot<Guid>
{
    private StorefrontRedirect()
    {
    }

    public StorefrontRedirect(
        Guid tenantId,
        Guid storefrontId,
        string sourcePath,
        string targetPath,
        bool isPermanent = true,
        bool isActive = true)
        : base(Ids.New(), tenantId)
    {
        StorefrontId = storefrontId;
        SourcePath = NormalizePath(sourcePath);
        TargetPath = NormalizePath(targetPath);
        IsPermanent = isPermanent;
        IsActive = isActive;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public Guid StorefrontId { get; private set; }
    public string SourcePath { get; private set; } = string.Empty;
    public string TargetPath { get; private set; } = string.Empty;
    public bool IsPermanent { get; private set; } = true;
    public bool IsActive { get; private set; } = true;
    public DateTimeOffset UpdatedAt { get; private set; }

    public void Update(string sourcePath, string targetPath, bool isPermanent, bool isActive)
    {
        SourcePath = NormalizePath(sourcePath);
        TargetPath = NormalizePath(targetPath);
        IsPermanent = isPermanent;
        IsActive = isActive;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    private static string NormalizePath(string path)
    {
        var clean = path.Trim();
        if (!clean.StartsWith('/'))
            clean = "/" + clean;
        return clean.ToLowerInvariant();
    }
}

/// <summary>
/// Políticas legais e comerciais editáveis da loja (docs/30 §3 e RN-STF-06).
/// </summary>
public sealed class StorefrontPolicy : AggregateRoot<Guid>
{
    private StorefrontPolicy()
    {
    }

    public StorefrontPolicy(
        Guid tenantId,
        Guid storefrontId,
        PolicyType type,
        string title,
        string content,
        bool isActive = true)
        : base(Ids.New(), tenantId)
    {
        StorefrontId = storefrontId;
        Type = type;
        Title = title.Trim();
        Content = content;
        IsActive = isActive;
        LastUpdated = DateTimeOffset.UtcNow;
    }

    public Guid StorefrontId { get; private set; }
    public PolicyType Type { get; private set; }
    public string Title { get; private set; } = string.Empty;
    public string Content { get; private set; } = string.Empty;
    public bool IsActive { get; private set; } = true;
    public DateTimeOffset LastUpdated { get; private set; }

    public void Update(string title, string content, bool isActive)
    {
        Title = title.Trim();
        Content = content;
        IsActive = isActive;
        LastUpdated = DateTimeOffset.UtcNow;
    }

    public static StorefrontPolicy CreateDefault(Guid tenantId, Guid storefrontId, PolicyType type, string companyName, string? cnpj = null, string? email = null)
    {
        var safeCompany = string.IsNullOrWhiteSpace(companyName) ? "Nossa Loja" : companyName.Trim();
        var safeCnpj = string.IsNullOrWhiteSpace(cnpj) ? "00.000.000/0000-00" : cnpj.Trim();
        var safeEmail = string.IsNullOrWhiteSpace(email) ? "contato@loja.com.br" : email.Trim();

        return type switch
        {
            PolicyType.Privacy => new StorefrontPolicy(
                tenantId,
                storefrontId,
                type,
                "Política de Privacidade (LGPD)",
                $@"# Política de Privacidade de {safeCompany}

A sua privacidade é de extrema importância para nós. Esta política descreve como tratamos e protegemos os seus dados pessoais, em total conformidade com a Lei Geral de Proteção de Dados Pessoais (LGPD - Lei nº 13.709/2018).

## 1. Dados Coletados
Coletamos as informações necessárias para a operacionalização dos pedidos e navegação segura:
- Dados de identificação: Nome completo, CPF/CNPJ, e-mail e telefone de contato.
- Dados de entrega: Endereço completo, CEP, número e complemento.
- Dados de navegação: Endereço IP, dados de cookies essenciais e métricas de desempenho.

## 2. Finalidade do Tratamento
Os dados fornecidos são utilizados estritamente para:
- Processar, faturar e entregar os produtos adquiridos.
- Enviar notificações sobre o status da compra e rastreamento da entrega via e-mail e WhatsApp oficial.
- Cumprimento de obrigações legais e fiscais (emissão de NF-e).

## 3. Direitos do Titular (LGPD)
Você possui o direito de confirmar a existência de tratamento, acessar seus dados, solicitar a correção de dados incompletos ou a eliminação dos dados tratados com base em consentimento através do nosso canal de atendimento: {safeEmail}.

**{safeCompany}** · CNPJ: {safeCnpj}
"),

            PolicyType.ReturnsAndRefunds => new StorefrontPolicy(
                tenantId,
                storefrontId,
                type,
                "Trocas e Devoluções",
                $@"# Política de Trocas e Devoluções

Esta política segue rigorosamente as diretrizes do Código de Defesa do Consumidor (Lei nº 8.078/1990).

## 1. Direito de Arrependimento (Art. 49 do CDC)
Para compras realizadas em nossos canais digitais, você tem o direito de desistir da compra no prazo de **7 (sete) dias corridos**, a contar da data de recebimento do produto.

### Condições para Devolução:
- O produto deve ser devolvido em sua embalagem original, sem indícios de uso e acompanhado da nota fiscal e todos os acessórios.
- O frete de retorno em caso de arrependimento dentro do prazo legal é de responsabilidade de {safeCompany}.

## 2. Produtos com Defeito ou Avaria
Caso identifique defeito de fabricação ou danos causados pelo transporte, entre em contato imediatamente em até 30 dias (produtos não duráveis) ou 90 dias (produtos duráveis).

## 3. Prazos e Formas de Reembolso
- **Pix:** Reembolsado na mesma chave e conta de origem em até 2 dias úteis após a conferência da mercadoria devolvida.
- **Cartão de Crédito:** O estorno será solicitado à operadora em até 2 dias úteis, refletindo em até duas faturas subsequentes.
- **Crédito em Loja:** Disponibilizado de forma imediata após a aprovação para novas compras.
"),

            PolicyType.ShippingAndDelivery => new StorefrontPolicy(
                tenantId,
                storefrontId,
                type,
                "Envio e Prazos de Entrega",
                $@"# Prazos e Informações de Entrega

Trabalhamos com transportadoras parceiras e Correios para garantir que seu pedido chegue rápido e seguro.

## 1. Prazo de Postagem
Após a confirmação do pagamento, seu pedido é separado e embalado em até 1 dia útil. Produtos com prazo de fabricação artesanal ou sob encomenda têm esse prazo somado ao prazo de envio.

## 2. Rastreamento
Assim que a etiqueta for emitida e o pacote coletado, você receberá o código de rastreamento no seu e-mail e WhatsApp para acompanhar o trajeto em tempo real.

## 3. Retirada na Loja
Se você optou pela retirada na loja, aguarde a confirmação de que o pedido está pronto antes de se dirigir à nossa unidade.
"),

            PolicyType.TermsOfService => new StorefrontPolicy(
                tenantId,
                storefrontId,
                type,
                "Termos e Condições de Uso",
                $@"# Termos de Uso - {safeCompany}

Ao navegar ou realizar compras em nosso site, você concorda com os termos e condições descritos abaixo.

1. **Preços e Estoque:** Os preços exibidos são válidos para compras realizadas no ato da navegação e podem ser atualizados a qualquer momento. Em caso de divergência de preço no carrinho, prevalece o valor exibido na tela de revisão do checkout.
2. **Propriedade Intelectual:** Todo o conteúdo deste site (textos, imagens, logotipos e layout) pertence a {safeCompany} ou aos seus fornecedores e é protegido pela legislação de direitos autorais.
3. **Atendimento:** Para dúvidas sobre pedidos, produtos ou termos, fale conosco pelo e-mail {safeEmail}.
"),

            PolicyType.PaymentMethods => new StorefrontPolicy(
                tenantId,
                storefrontId,
                type,
                "Formas de Pagamento",
                $@"# Formas de Pagamento Aceitas

Disponibilizamos métodos rápidos, práticos e 100% seguros:

- **Pix:** Confirmação em tempo real com QR Code dinâmico do Banco Central e código copia e cola. Desconto exclusivo aplicado automaticamente no checkout!
- **Cartão de Crédito:** Parcelamento facilitado em até 12x com ambiente criptografado e seguro diretamente com o processador.
- **Boleto Bancário:** Compensação bancária em até 3 dias úteis.
"),
            _ => throw new ArgumentOutOfRangeException(nameof(type), type, "Tipo de política não suportado.")
        };
    }
}

/// <summary>
/// Índice global "domínio → empresa/vitrine" (sem RLS, ADR-008): resolve o tenant de uma requisição
/// pública pelo host antes de existir tenant no contexto. Guarda só o domínio e os ids — nenhum dado de negócio.
/// O domínio é único na plataforma: duas empresas não podem responder pelo mesmo endereço.
/// </summary>
[Orbe.SharedKernel.Domain.TenantExempt]
public sealed class StorefrontDomainEntry
{
    private StorefrontDomainEntry()
    {
    }

    public StorefrontDomainEntry(string host, Guid tenantId, Guid storefrontId)
    {
        Host = host;
        TenantId = tenantId;
        StorefrontId = storefrontId;
    }

    public string Host { get; private set; } = string.Empty;

    public Guid TenantId { get; private set; }

    public Guid StorefrontId { get; private set; }
}
