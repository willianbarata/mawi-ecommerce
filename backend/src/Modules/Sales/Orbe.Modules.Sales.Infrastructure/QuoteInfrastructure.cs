using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Orbe.Application.Messaging;
using Orbe.Application.Pagination;
using Orbe.Infrastructure.Documents;
using Orbe.Infrastructure.Persistence;
using Orbe.Modules.Organization.Contracts;
using Orbe.Modules.Sales.Application;
using Orbe.Modules.Sales.Contracts;
using Orbe.Modules.Sales.Domain;
using Orbe.Web.Auth;
using Orbe.Web.Http;

namespace Orbe.Modules.Sales.Infrastructure;

internal sealed class QuoteConfiguration : IEntityTypeConfiguration<Quote>
{
    public void Configure(EntityTypeBuilder<Quote> b)
    {
        b.ToTable("quotes");
        b.HasKey(x => x.Id);
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.CustomerName).HasMaxLength(160);
        b.Property(x => x.CustomerPhone).HasMaxLength(30);
        b.Property(x => x.DiscountAmount).HasPrecision(18, 2);
        b.Property(x => x.DeliveryFee).HasPrecision(18, 2);
        b.Property(x => x.Conditions).HasMaxLength(1000);
        b.Property(x => x.Notes).HasMaxLength(1000);
        b.Property<List<QuoteLine>>("_lines").HasColumnName("lines").HasJsonConversion();
        b.Ignore(x => x.Lines);
        b.Ignore(x => x.Subtotal);
        b.Ignore(x => x.PromotionDiscounts);
        b.Ignore(x => x.Total);
        b.HasIndex(x => new { x.TenantId, x.Number }).IsUnique();
        b.HasIndex(x => new { x.TenantId, x.Status });
    }
}

internal sealed class QuoteRepository(SalesDbContext db) : IQuoteRepository
{
    public Task<Quote?> GetAsync(Guid id, CancellationToken cancellationToken) => db.Quotes.SingleOrDefaultAsync(q => q.Id == id, cancellationToken);

    public async Task<PagedResult<Quote>> SearchAsync(string? text, string? status, PageRequest page, CancellationToken cancellationToken)
    {
        var query = db.Quotes.AsNoTracking().AsQueryable();
        if (Enum.TryParse<QuoteStatus>(status, true, out var s))
        {
            query = query.Where(q => q.Status == s);
        }

        if (!string.IsNullOrWhiteSpace(text))
        {
            var t = text.Trim().TrimStart('#');
            query = long.TryParse(t, out var number)
                ? query.Where(q => q.Number == number)
                : query.Where(q => EF.Functions.ILike(q.CustomerName!, $"%{t}%") || EF.Functions.ILike(q.CustomerPhone!, $"%{t}%"));
        }

        var items = await query.OrderByDescending(q => q.Number).Skip(page.Skip).Take(page.SafePageSize).ToListAsync(cancellationToken);
        var total = page.Skip == 0 && items.Count < page.SafePageSize ? items.Count : await query.LongCountAsync(cancellationToken);
        return new PagedResult<Quote>(items, page.SafePage, page.SafePageSize, total);
    }

    public void Add(Quote quote) => db.Quotes.Add(quote);
}

/// <summary>Orçamento em A4 (gerador próprio, sem dependências — ADR-009/docs 10 §12).</summary>
internal sealed class QuoteDocument : IQuoteDocument
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    public byte[] Render(Quote quote, CompanyProfile? company, DateOnly today)
    {
        const double Left = 18;
        const double Right = 192;
        var pdf = new SimplePdf();
        var page = pdf.AddPage(210, 297);
        var y = 22d;

        // Cabeçalho da empresa.
        page.Text(Left, y, company?.Name ?? "Orçamento", 16, PdfFont.Bold);
        page.TextRight(Right, y, $"ORÇAMENTO Nº {quote.Number}", 12, PdfFont.Bold);
        y += 6;
        var contact = string.Join(" · ", new[] { company?.Document is { } d ? $"CNPJ {FormatDocument(d)}" : null, company?.Phone is { } p ? FormatPhone(p) : null, company?.Email }.Where(x => x is not null));
        if (contact.Length > 0)
        {
            page.Text(Left, y, SimplePdf.Fit(contact, 120, 8.5), 8.5);
        }

        page.TextRight(Right, y, $"Emitido em {quote.CreatedOn.ToOffset(TimeSpan.FromHours(-3)):dd/MM/yyyy}", 8.5);
        y += 4.5;
        if (company?.AddressLine is { } address)
        {
            page.Text(Left, y, SimplePdf.Fit(address, 130, 8.5), 8.5);
        }

        page.TextRight(Right, y, $"Válido até {quote.ValidUntil:dd/MM/yyyy}", 8.5, PdfFont.Bold);
        y += 5;
        page.Line(Left, y, Right, y, 1);
        y += 8;

        // Cliente.
        page.Text(Left, y, "Cliente", 8.5, PdfFont.Bold);
        y += 5;
        page.Text(Left, y, quote.CustomerName ?? "A/C", 11);
        if (quote.CustomerPhone is { } phone)
        {
            page.TextRight(Right, y, FormatPhone(phone), 10);
        }

        y += 10;

        // Itens.
        const double QtyX = 120;
        const double PriceX = 155;
        page.Text(Left, y, "Item", 8.5, PdfFont.Bold);
        page.TextRight(QtyX, y, "Qtde", 8.5, PdfFont.Bold);
        page.TextRight(PriceX, y, "Unitário", 8.5, PdfFont.Bold);
        page.TextRight(Right, y, "Total", 8.5, PdfFont.Bold);
        y += 2;
        page.Line(Left, y, Right, y, 0.5);
        y += 5;
        foreach (var line in quote.Lines)
        {
            if (y > 250)
            {
                page = pdf.AddPage(210, 297);
                y = 22;
            }

            page.Text(Left, y, SimplePdf.Fit(line.Name, QtyX - Left - 18, 9.5), 9.5);
            page.TextRight(QtyX, y, $"{line.Quantity.ToString("0.###", PtBr)} {line.Unit}", 9.5);
            page.TextRight(PriceX, y, Money(line.UnitPrice), 9.5);
            page.TextRight(Right, y, Money(line.Total), 9.5);
            if (line.PromotionDiscount > 0 || line.Sku is not null)
            {
                y += 4;
                var detail = string.Join(" · ", new[] { line.Sku, line.PromotionDiscount > 0 ? $"promoção −{Money(line.PromotionDiscount)}" : null }.Where(x => x is not null));
                page.Text(Left, y, detail, 7.5);
            }

            y += 6.5;
        }

        page.Line(Left, y - 2, Right, y - 2, 0.5);
        y += 4;

        // Totais.
        void Row(string label, string value, bool strong = false)
        {
            page.TextRight(PriceX, y, label, strong ? 11 : 9.5, strong ? PdfFont.Bold : PdfFont.Regular);
            page.TextRight(Right, y, value, strong ? 11 : 9.5, strong ? PdfFont.Bold : PdfFont.Regular);
            y += strong ? 7 : 5.5;
        }

        Row("Itens", Money(quote.Subtotal));
        if (quote.PromotionDiscounts > 0)
        {
            Row("Promoções", $"−{Money(quote.PromotionDiscounts)}");
        }

        if (quote.DiscountAmount > 0)
        {
            Row("Desconto", $"−{Money(quote.DiscountAmount)}");
        }

        if (quote.DeliveryFee > 0)
        {
            Row("Entrega", Money(quote.DeliveryFee));
        }

        y += 1;
        Row("TOTAL", Money(quote.Total), strong: true);
        y += 6;

        foreach (var (title, text) in new[] { ("Condições", quote.Conditions), ("Observações", quote.Notes) })
        {
            if (text is null)
            {
                continue;
            }

            page.Text(Left, y, title, 8.5, PdfFont.Bold);
            y += 5;
            foreach (var wrapped in SimplePdf.Wrap(text.Replace('\n', ' '), Right - Left, 9, 6))
            {
                page.Text(Left, y, wrapped, 9);
                y += 4.5;
            }

            y += 4;
        }

        if (quote.IsExpired(today))
        {
            page.Text(Left, y, "Atenção: este orçamento está vencido. Os preços podem ter mudado.", 9, PdfFont.Bold);
        }

        page.Text(Left, 285, "Preços válidos até a data indicada, sujeitos à disponibilidade de estoque.", 7.5);
        return pdf.ToBytes();
    }

    private static string Money(decimal value) => value.ToString("C", PtBr).Replace(' ', ' ');

    /// <summary>"5511987654321" → "(11) 98765-4321".</summary>
    private static string FormatPhone(string phone)
    {
        var digits = new string(phone.Where(char.IsDigit).ToArray());
        if (digits.Length is 12 or 13 && digits.StartsWith("55", StringComparison.Ordinal))
        {
            digits = digits[2..];
        }

        return digits.Length switch
        {
            11 => $"({digits[..2]}) {digits[2..7]}-{digits[7..]}",
            10 => $"({digits[..2]}) {digits[2..6]}-{digits[6..]}",
            _ => phone,
        };
    }

    private static string FormatDocument(string d) =>
        d.Length == 14 ? $"{d[..2]}.{d[2..5]}.{d[5..8]}/{d[8..12]}-{d[12..]}" : d;
}

public sealed partial class SalesModule
{
    internal static void MapQuoteEndpoints(IEndpointRouteBuilder api)
    {
        var g = api.MapGroup("/sales/quotes").WithTags("Sales");

        g.MapGet("/", async ([AsParameters] SearchQuotesRequest q, IDispatcher d, CancellationToken ct) =>
                (await d.Send(new SearchQuotesQuery(q.Q, q.Status, q.Page ?? 1, q.PageSize ?? 25), ct)).ToHttp())
            .RequirePermission(SalesPermissions.OrdersRead)
            .Produces<PagedResult<QuoteSummaryDto>>()
            .WithName("SearchQuotes");

        g.MapGet("/{id:guid}", async (Guid id, IDispatcher d, CancellationToken ct) => (await d.Send(new GetQuoteQuery(id), ct)).ToHttp())
            .RequirePermission(SalesPermissions.OrdersRead)
            .Produces<QuoteDto>()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithName("GetQuote");

        g.MapGet("/{id:guid}/pdf", async (Guid id, IDispatcher d, CancellationToken ct) =>
            {
                var result = await d.Send(new QuotePdfQuery(id), ct);
                return result.IsSuccess ? Results.File(result.Value.Content, "application/pdf", result.Value.FileName) : result.ToHttp();
            })
            .RequirePermission(SalesPermissions.OrdersRead)
            .Produces<Stream>(StatusCodes.Status200OK, "application/pdf")
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithName("GetQuotePdf");

        g.MapPost("/", async (SaveQuoteCommand body, IDispatcher d, CancellationToken ct) =>
                (await d.Send(body with { Id = null }, ct)).ToCreated(q => $"/api/v1/sales/quotes/{q.Id}"))
            .RequirePermission(SalesPermissions.OrdersWrite)
            .Produces<QuoteDto>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .WithName("CreateQuote");

        g.MapPut("/{id:guid}", async (Guid id, SaveQuoteCommand body, IDispatcher d, CancellationToken ct) => (await d.Send(body with { Id = id }, ct)).ToHttp())
            .RequirePermission(SalesPermissions.OrdersWrite)
            .Produces<QuoteDto>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithName("UpdateQuote");

        g.MapPost("/{id:guid}/convert", async (Guid id, ConvertQuoteRequest? body, IDispatcher d, CancellationToken ct) =>
                (await d.Send(new ConvertQuoteCommand(id, body?.Channel ?? "Phone", body?.ServiceType ?? "Pickup"), ct)).ToHttp())
            .RequirePermission(SalesPermissions.OrdersWrite)
            .Produces<ConvertQuoteResult>()
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithName("ConvertQuote");

        g.MapPost("/{id:guid}/reject", async (Guid id, IDispatcher d, CancellationToken ct) => (await d.Send(new RejectQuoteCommand(id), ct)).ToHttp())
            .RequirePermission(SalesPermissions.OrdersWrite)
            .Produces<QuoteDto>()
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithName("RejectQuote");

        g.MapPost("/{id:guid}/send-whatsapp", async (Guid id, SendQuoteWhatsAppApiRequest? body, IDispatcher d, CancellationToken ct) =>
                (await d.Send(new SendQuoteWhatsAppCommand(id, body?.Phone), ct)).ToHttp())
            .RequirePermission(SalesPermissions.OrdersWrite)
            .Produces<SendQuoteWhatsAppResult>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithName("SendQuoteWhatsApp");
    }
}

public sealed record SendQuoteWhatsAppApiRequest(string? Phone = null);

public sealed record SearchQuotesRequest(
    [property: Microsoft.AspNetCore.Mvc.FromQuery(Name = "q")] string? Q,
    [property: Microsoft.AspNetCore.Mvc.FromQuery(Name = "status")] string? Status,
    [property: Microsoft.AspNetCore.Mvc.FromQuery(Name = "page")] int? Page,
    [property: Microsoft.AspNetCore.Mvc.FromQuery(Name = "pageSize")] int? PageSize);

public sealed record ConvertQuoteRequest(string? Channel, string? ServiceType);
