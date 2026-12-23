using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;
using Mawi.Application.Abstractions;
using Mawi.Application.Messaging;
using Mawi.Modules.Catalog.Domain;
using Mawi.Modules.Inventory.Contracts;
using Mawi.SharedKernel.Results;
using Mawi.SharedKernel.Time;
using Microsoft.Extensions.Logging;

namespace Mawi.Modules.Catalog.Application;

// ---------- Importação de planilha (CA-CAT-04 e SPEC-CAT-001) ----------

public sealed record ImportError(int Line, string Message);

public sealed record ImportWarning(int Line, string Message);

public sealed record ImportPreviewVariant(string Label, string? Sku, decimal? Price, decimal? Stock);

/// <summary>Produto aceito, como fica depois da importação. <c>Photos</c> são os nomes citados no arquivo.</summary>
public sealed record ImportPreviewItem(
    int Line,
    string? Sku,
    string Name,
    bool IsNew,
    decimal Price,
    string? Category,
    decimal? Stock,
    IReadOnlyList<ImportPreviewVariant> Variants,
    IReadOnlyList<string> Photos);

/// <summary>
/// Relatório da importação. <c>Variants</c> e <c>StockUnits</c> contam o que é novo; <c>Items</c> só vem na prévia.
/// </summary>
public sealed record ImportResult(
    bool DryRun,
    int Created,
    int Updated,
    int Variants,
    decimal StockUnits,
    int Photos,
    IReadOnlyList<ImportError> Errors,
    IReadOnlyList<ImportWarning> Warnings,
    IReadOnlyList<ImportPreviewItem> Items);

/// <summary>
/// Importa CSV com uma linha por tamanho; linhas com o mesmo SKU formam um produto (RN-CAT-07).
/// Produtos válidos são gravados; os inválidos voltam no relatório com a linha e o motivo. SKU existente = atualização.
/// </summary>
public sealed record ImportItemsCommand(string Csv, bool DryRun = false, IReadOnlyDictionary<string, Guid>? Images = null, bool Publish = true) : ICommand<ImportResult>;

internal sealed partial class ImportItemsHandler(
    ITenantContext tenant,
    ICatalogRepository repository,
    IInventoryService inventory,
    ItemImageResolver images,
    IClock clock,
    ICurrentUser user,
    ILogger<ImportItemsHandler> logger) : ICommandHandler<ImportItemsCommand, ImportResult>
{
    public const int MaxLines = 10_000;
    private const int SkuMaxLength = 60;
    private const int AttributeMaxLength = 60;
    private const int MaxPhotos = 20;
    private const string SizeName = "Tamanho";
    private const string ColorName = "Cor";

    public async Task<Result<ImportResult>> Handle(ImportItemsCommand request, CancellationToken cancellationToken)
    {
        var started = Stopwatch.GetTimestamp();
        var parsed = CsvTable.Parse(request.Csv);
        if (parsed.IsFailure)
        {
            return parsed.Error;
        }

        var table = parsed.Value;
        if (table.Rows.Count > MaxLines)
        {
            return Error.Validation("catalog.import.too_large", $"Importe no máximo {MaxLines} linhas por vez.");
        }

        var columns = new Columns(table);
        if (columns.Name < 0 || columns.Price < 0)
        {
            return Error.Validation("catalog.import.missing_columns", "A planilha precisa das colunas 'nome' e 'preco'.");
        }

        var rows = table.Rows.Select(r => new Row(r, columns)).ToList();

        // CA-CAT-15: conferido antes de qualquer gravação.
        if (rows.Any(r => r.StockText is not null) && !user.HasPermission(InventoryPermissions.StockWrite))
        {
            return Error.Forbidden("catalog.import.stock_forbidden", "Você não tem permissão para lançar estoque. Apague a coluna 'estoque' ou peça a quem tem acesso.");
        }

        var run = new Run(tenant.RequireTenantId(), request, await repository.GetCategoriesAsync(cancellationToken));
        var groups = Group(rows, columns.Size >= 0 || columns.Color >= 0, run.Errors);
        var skus = groups.Where(g => g.Sku is not null).Select(g => g.Sku!).ToList();

        // 1º tudo é aplicado em cópias não rastreadas: um produto com erro nunca deixa mudança pela metade para gravar.
        var existing = (await repository.GetItemsBySkuAsync(skus, false, cancellationToken)).ToDictionary(i => i.Sku!);
        var existingIds = existing.Values.Select(i => i.Id).ToList();
        if (existingIds.Count > 0)
        {
            run.Moved = await inventory.WithMovementsAsync(existingIds, cancellationToken);
            var levels = await inventory.GetLevelsAsync(existingIds.Select(id => (id, (Guid?)null)), null, cancellationToken);
            run.WithPlainBalance = levels.Where(l => l.OnHand != 0 || l.Reserved != 0).Select(l => l.ItemId).ToHashSet();
        }

        await CheckBarcodesAsync(groups, existing, run, cancellationToken);
        await CheckImagesAsync(groups, run, cancellationToken);

        var accepted = new List<(ProductRows Group, Applied Applied)>();
        foreach (var group in groups)
        {
            if (run.Rejected.Contains(group))
            {
                continue;
            }

            var applied = Apply(group, group.Sku is null ? null : existing.GetValueOrDefault(group.Sku), run);
            if (applied is not null)
            {
                accepted.Add((group, applied));
            }
        }

        // 2º só os aceitos são gravados.
        var stock = accepted.SelectMany(a => a.Applied.Stock).ToList();
        var stockUnits = stock.Sum(s => s.Quantity);
        if (!request.DryRun && accepted.Count > 0)
        {
            stock = await SaveAsync(accepted, run, cancellationToken);
            stockUnits = await PostStockAsync(stock, accepted[0].Group.Line, run, cancellationToken);
        }

        var result = new ImportResult(
            request.DryRun,
            accepted.Count(a => a.Applied.IsNew),
            accepted.Count(a => !a.Applied.IsNew),
            accepted.Sum(a => a.Applied.NewVariants),
            stockUnits,
            accepted.Sum(a => a.Applied.Photos),
            run.Errors.OrderBy(e => e.Line).ToList(),
            run.Warnings.OrderBy(w => w.Line).ToList(),
            request.DryRun ? accepted.Select(a => a.Applied.Preview).ToList() : []);
        LogImported(run.TenantId, result.DryRun, result.Created, result.Updated, result.Variants, result.Warnings.Count, result.Errors.Count, Stopwatch.GetElapsedTime(started).TotalMilliseconds);
        return result;
    }

    /// <summary>
    /// RN-CAT-07: um grupo por SKU; linha sem SKU é um produto sozinho. No formato antigo (sem tamanho nem cor),
    /// SKU repetido continua sendo erro só da repetição (CA-CAT-04).
    /// </summary>
    private static List<ProductRows> Group(List<Row> rows, bool hasSizes, List<ImportError> errors)
    {
        var groups = new List<ProductRows>();
        var bySku = new Dictionary<string, ProductRows>();
        foreach (var row in rows)
        {
            if (row.Sku is null || !bySku.TryGetValue(row.Sku, out var group))
            {
                group = new ProductRows(row.Sku, []);
                groups.Add(group);
                if (row.Sku is not null)
                {
                    bySku[row.Sku] = group;
                }
            }
            else if (!hasSizes)
            {
                errors.Add(new ImportError(row.Line, $"SKU {row.Sku} repetido na planilha."));
                continue;
            }

            group.Rows.Add(row);
        }

        return groups;
    }

    /// <summary>RN-CAT-01: código de barras único na empresa e dentro do arquivo.</summary>
    private async Task CheckBarcodesAsync(List<ProductRows> groups, Dictionary<string, CatalogItem> existing, Run run, CancellationToken cancellationToken)
    {
        var owners = new Dictionary<string, Row>();
        foreach (var group in groups)
        {
            foreach (var row in group.Rows.Where(r => r.Barcode is not null))
            {
                if (row.Barcode!.Length > 30 || !row.Barcode.All(char.IsLetterOrDigit))
                {
                    run.Reject(group, row.Line, $"Código de barras inválido: '{row.Barcode}'. No Excel, formate a coluna como texto.");
                }
                else if (!owners.TryAdd(row.Barcode, row))
                {
                    run.Reject(group, row.Line, $"Código de barras {row.Barcode} repetido (já está na linha {owners[row.Barcode].Line}).");
                }
            }
        }

        // Uma consulta para o arquivo inteiro; uma por produto só se houver conflito ou reimportação.
        if (owners.Count == 0 || !await repository.BarcodeExistsAsync(owners.Keys, null, cancellationToken))
        {
            return;
        }

        foreach (var group in groups.Where(g => !run.Rejected.Contains(g)))
        {
            var codes = group.Rows.Where(r => r.Barcode is not null).Select(r => r.Barcode!).ToList();
            var ownId = group.Sku is null ? null : existing.GetValueOrDefault(group.Sku)?.Id;
            if (codes.Count > 0 && await repository.BarcodeExistsAsync(codes, ownId, cancellationToken))
            {
                run.Reject(group, group.Line, CatalogErrors.BarcodeDuplicated.Message);
            }
        }
    }

    /// <summary>CA-CAT-14: foto de outra empresa (ou que não terminou de subir) rejeita o produto, sem dizer por quê.</summary>
    private async Task CheckImagesAsync(List<ProductRows> groups, Run run, CancellationToken cancellationToken)
    {
        List<string> Refs(ProductRows group) => group.Photos.Where(run.Images.ContainsKey).Select(p => run.Images[p].ToString()).ToList();

        var all = groups.SelectMany(Refs).Distinct().ToList();
        if (all.Count == 0 || (await images.ValidateAsync(all, cancellationToken)).IsSuccess)
        {
            return;
        }

        foreach (var group in groups)
        {
            var valid = await images.ValidateAsync(Refs(group), cancellationToken);
            if (valid.IsFailure)
            {
                run.Reject(group, group.Line, valid.Error.Message);
            }
        }
    }

    /// <summary>Aplica as linhas ao produto. Devolve nulo (e registra os erros) se alguma linha for inválida (RN-CAT-11).</summary>
    private Applied? Apply(ProductRows group, CatalogItem? existing, Run run)
    {
        var errorsBefore = run.Errors.Count;
        void Fail(int line, string message) => run.Errors.Add(new ImportError(line, message));

        var hasVariants = group.Rows.Any(r => r.HasAttributes);
        foreach (var row in group.Rows)
        {
            if (row.Price is null)
            {
                Fail(row.Line, $"Preço inválido: '{row.PriceText}'.");
            }

            if (row.CostText is not null && row.Cost is null)
            {
                Fail(row.Line, $"Custo inválido: '{row.CostText}'.");
            }

            if (row.StockText is not null && row.Stock is null)
            {
                Fail(row.Line, $"Estoque inválido: '{row.StockText}'.");
            }

            if (row.Sku is null && (row.HasAttributes || row.StockText is not null))
            {
                Fail(row.Line, "Informe o SKU: ele é obrigatório para produto com tamanho, cor ou estoque.");
            }

            if (row.Sku?.Length > SkuMaxLength)
            {
                Fail(row.Line, $"SKU com mais de {SkuMaxLength} caracteres.");
            }

            if (row.Size is not null && ExcelDate().IsMatch(row.Size))
            {
                Fail(row.Line, $"O Excel transformou o tamanho em data ('{row.Size}'). Formate a coluna como texto e digite de novo.");
            }

            if (row.Size?.Length > AttributeMaxLength || row.Color?.Length > AttributeMaxLength)
            {
                Fail(row.Line, $"Tamanho e cor aceitam até {AttributeMaxLength} caracteres.");
            }

            if (hasVariants && !row.HasAttributes)
            {
                Fail(row.Line, "Falta o tamanho ou a cor nesta linha: as outras linhas do produto têm.");
            }
            else if (group.Rows.Count > 1 && !hasVariants && row != group.Rows[0])
            {
                Fail(row.Line, $"SKU {row.Sku} repetido na planilha, sem tamanho nem cor para diferenciar.");
            }
            else if ((row.Size is null) != (group.Rows[0].Size is null) || (row.Color is null) != (group.Rows[0].Color is null))
            {
                Fail(row.Line, "Preencha as mesmas colunas (tamanho e cor) em todas as linhas do produto.");
            }
        }

        if (hasVariants && existing is { Variants.Count: 0 } && run.WithPlainBalance.Contains(existing.Id))
        {
            Fail(group.Line, "Este produto já tem estoque sem tamanho. Zere o saldo em Estoque → Ajuste antes de importar os tamanhos.");
        }

        if (!hasVariants && existing is { Variants.Count: > 0 } && group.Rows.Any(r => r.Stock is not null || r.Barcode is not null))
        {
            Fail(group.Line, "Este produto tem tamanhos: informe o tamanho de cada linha para lançar estoque ou código de barras.");
        }

        if (run.Errors.Count > errorsBefore)
        {
            return null;
        }

        var first = group.Rows[0];
        var price = first.Price!.Value;
        var categoryName = group.First(r => r.Category);
        var category = run.FindOrCreateCategory(categoryName);
        if (category is { IsFailure: true })
        {
            Fail(group.Line, $"Categoria inválida: '{categoryName}'.");
            return null;
        }

        var item = existing;
        if (item is null)
        {
            var created = CatalogItem.Create(run.TenantId, ParseType(group.First(r => r.Type)), group.First(r => r.Name) ?? string.Empty, group.Sku, price, group.First(r => r.Unit) ?? "UN");
            if (created.IsFailure)
            {
                Fail(group.Line, created.Error.Message);
                return null;
            }

            item = created.Value;
            if (!run.Request.Publish)
            {
                item.MarkDraft();
            }
        }

        var steps = new[]
        {
            item.UpdateDetails(
                group.First(r => r.Name) ?? item.Name,
                group.Sku,
                item.ShortDescription,
                group.First(r => r.Description) ?? item.Description,
                category?.Value.Id ?? item.CategoryId,
                item.BrandId,
                group.First(r => r.Unit) ?? item.Unit,
                item.Fractional,
                item.TrackStock,
                item.WeightKg,
                item.Tags),
            item.ChangePrice(price, group.Rows.Select(r => r.Cost).FirstOrDefault(c => c is not null) ?? item.CostPrice, item.CompareAtPrice, clock.UtcNow, user.UserId),
            !hasVariants && first.Barcode is { } ean ? item.SetBarcodes([ean]) : Result.Success(),
            group.First(r => r.Ncm) is { } ncm ? item.SetFiscal(item.Fiscal with { Ncm = new string(ncm.Where(char.IsDigit).ToArray()) }) : Result.Success(),
        };
        if (steps.FirstOrDefault(s => s.IsFailure) is { } failure)
        {
            Fail(group.Line, failure.Error.Message);
            return null;
        }

        var before = item.Variants.Count;
        var targets = new List<(Row Row, Variant? Variant)>();
        if (hasVariants)
        {
            var seen = new HashSet<Guid>();
            foreach (var row in group.Rows)
            {
                var variant = ApplyVariant(item, row, price);
                if (variant.IsFailure)
                {
                    Fail(row.Line, variant.Error.Message);
                }
                else if (!seen.Add(variant.Value.Id))
                {
                    Fail(row.Line, $"{variant.Value.Label} repetido neste produto.");
                }
                else
                {
                    targets.Add((row, variant.Value));
                }
            }
        }
        else
        {
            targets.Add((first, null));
        }

        foreach (var (row, _) in targets.Where(t => t.Row.Stock is { } s && !item.Fractional && decimal.Truncate(s) != s))
        {
            Fail(row.Line, $"Estoque inválido: '{row.StockText}'. Este produto é vendido por unidade inteira.");
        }

        if (run.Errors.Count > errorsBefore)
        {
            return null;
        }

        var stock = StockLines(item, targets, run);
        var photos = ApplyPhotos(item, group, existing is null, run);
        var preview = new ImportPreviewItem(
            group.Line,
            item.Sku,
            item.Name,
            existing is null,
            item.Price,
            categoryName,
            hasVariants ? null : first.Stock,
            targets.Where(t => t.Variant is not null).Select(t => new ImportPreviewVariant(t.Variant!.Label, t.Variant.Sku, t.Variant.Price, t.Row.Stock)).ToList(),
            group.Photos);
        return new Applied(item, existing is null, item.Variants.Count - before, stock, photos, preview, category?.Value);
    }

    /// <summary>RN-CAT-08 a RN-CAT-10: só a combinação da linha, com SKU completo e preço próprio quando difere do produto.</summary>
    private Result<Variant> ApplyVariant(CatalogItem item, Row row, decimal itemPrice)
    {
        // Produto já existente pode ter "tamanho" ou "TAMANHO" como nome do atributo: vale o que está cadastrado.
        var names = item.Variants.FirstOrDefault()?.Attributes.Keys.ToList() ?? [];
        string Name(string name) => names.Find(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase)) ?? name;

        var attributes = new Dictionary<string, string>();
        if (row.Size is not null)
        {
            attributes[Name(SizeName)] = row.Size;
        }

        if (row.Color is not null)
        {
            attributes[Name(ColorName)] = row.Color;
        }

        if (names.Count > 0 && (names.Count != attributes.Count || !names.All(attributes.ContainsKey)))
        {
            return Error.Validation("catalog.import.attributes", $"Este produto já é cadastrado por {string.Join(" e ", names)}: preencha as mesmas colunas.");
        }

        decimal? price = row.Price == itemPrice ? null : row.Price;
        if (price is { } p && decimal.Round(p, 4) != p)
        {
            return CatalogErrors.PricePrecision;
        }

        if (item.FindVariant(attributes) is { } current)
        {
            var updated = item.UpdateVariant(current.Id, current.Sku, row.Barcode ?? current.Barcode, price, current.IsActive, clock.UtcNow, user.UserId);
            return updated.IsFailure ? updated.Error : current;
        }

        // "19/20" e "19-20" viram o mesmo código: o segundo ganha um número no fim.
        var baseSku = CatalogItem.VariantSku(item.Sku!, attributes.Values);
        var sku = baseSku;
        for (var n = 2; item.Variants.Any(v => v.Sku == sku); n++)
        {
            sku = $"{baseSku}-{n}";
        }

        return sku.Length > SkuMaxLength
            ? Error.Validation("catalog.import.sku_too_long", $"O código do tamanho ({sku}) passa de {SkuMaxLength} caracteres: use um SKU menor.")
            : item.AddVariant(attributes, sku, row.Barcode, price);
    }

    /// <summary>RN-INV-08: saldo inicial só para quem nunca teve movimento; o resto é aviso.</summary>
    private static List<InitialBalanceLine> StockLines(CatalogItem item, List<(Row Row, Variant? Variant)> targets, Run run)
    {
        var lines = new List<InitialBalanceLine>();
        foreach (var (row, variant) in targets.Where(t => t.Row.Stock is not null))
        {
            var label = variant is null ? item.Name : $"{item.Name} ({variant.Label})";
            if (!item.TrackStock)
            {
                run.Warn(row.Line, $"{label}: estoque ignorado, este item não controla estoque.");
            }
            else if (run.Moved.Contains((item.Id, variant?.Id)))
            {
                run.Warn(row.Line, $"{label}: estoque não alterado, porque já tem movimento. Para corrigir, use Estoque → Ajuste.");
            }
            else if (row.Stock > 0)
            {
                lines.Add(new InitialBalanceLine(item.Id, variant?.Id, row.Stock.Value, row.Cost ?? item.CostPrice));
            }
        }

        return lines;
    }

    /// <summary>RN-CAT-13. Na prévia sem fotos enviadas, só conta as citadas: a tela sabe quais foram escolhidas.</summary>
    private static int ApplyPhotos(CatalogItem item, ProductRows group, bool isNew, Run run)
    {
        var cited = group.Photos;
        if (cited.Count == 0)
        {
            return 0;
        }

        if (cited.Count > MaxPhotos)
        {
            run.Warn(group.Line, $"{item.Name}: só as primeiras {MaxPhotos} fotos são usadas.");
            cited = cited.Take(MaxPhotos).ToList();
        }

        if (run.Request.DryRun && run.Images.Count == 0)
        {
            return cited.Count;
        }

        var missing = cited.Where(p => !run.Images.ContainsKey(p)).ToList();
        if (missing.Count > 0)
        {
            var kept = isNew ? string.Empty : " As fotos atuais foram mantidas.";
            run.Warn(group.Line, $"{item.Name}: foto não enviada: {string.Join(", ", missing)}.{kept}");
            if (!isNew)
            {
                return 0;
            }
        }

        var refs = cited.Where(run.Images.ContainsKey).Select(p => run.Images[p].ToString()).Distinct().ToList();
        item.SetImages(refs);
        return refs.Count;
    }

    private async Task<List<InitialBalanceLine>> SaveAsync(List<(ProductRows Group, Applied Applied)> accepted, Run run, CancellationToken cancellationToken)
    {
        var updates = accepted.Where(a => !a.Applied.IsNew).Select(a => a.Group.Sku!).ToList();
        var tracked = (await repository.GetItemsBySkuAsync(updates, true, cancellationToken)).ToDictionary(i => i.Sku!);
        var silent = run.Silent();
        var stock = new List<InitialBalanceLine>();
        foreach (var (group, applied) in accepted)
        {
            var final = applied;
            if (applied.IsNew)
            {
                repository.AddItem(applied.Item);
            }
            else if (tracked.TryGetValue(group.Sku!, out var item) && Apply(group, item, silent) is { } again)
            {
                item.MarkUpdated();
                final = again;
            }
            else
            {
                throw new InvalidOperationException($"O produto {group.Sku} mudou durante a importação.");
            }

            if (final.Category is { } category && run.NewCategories.Remove(category))
            {
                repository.AddCategory(category);
            }

            stock.AddRange(final.Stock);
        }

        await repository.SaveChangesAsync(cancellationToken);
        return stock;
    }

    /// <summary>
    /// O catálogo já foi gravado (outro contexto): se o saldo falhar, avisa em vez de esconder o que entrou.
    /// Reimportar o mesmo arquivo completa o que faltou.
    /// </summary>
    private async Task<decimal> PostStockAsync(List<InitialBalanceLine> stock, int line, Run run, CancellationToken cancellationToken)
    {
        if (stock.Count == 0)
        {
            return 0;
        }

        try
        {
            var posted = await inventory.SetInitialBalancesAsync(stock, cancellationToken);
            if (posted.IsSuccess)
            {
                return posted.Value;
            }

            LogStockFailed(null, run.TenantId, posted.Error.Code);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogStockFailed(ex, run.TenantId, "exception");
        }

        run.Warn(line, "Os produtos foram gravados, mas o estoque não. Importe o mesmo arquivo de novo para completar.");
        return 0;
    }

    private static ItemType ParseType(string? text) =>
        Enum.TryParse<ItemType>(text switch { "servico" or "serviço" => "Service", "insumo" => "Ingredient", var t => t }, true, out var type) ? type : ItemType.Product;

    private static decimal? ParseNumber(string? text)
    {
        var clean = text?.Replace("R$", string.Empty, StringComparison.OrdinalIgnoreCase).Trim();
        if (string.IsNullOrEmpty(clean))
        {
            return null;
        }

        // Aceita "1.234,56" (pt-BR) e "1234.56".
        var normalized = clean.Contains(',', StringComparison.Ordinal) ? clean.Replace(".", string.Empty, StringComparison.Ordinal).Replace(',', '.') : clean;
        return decimal.TryParse(normalized, NumberStyles.Number, CultureInfo.InvariantCulture, out var value) && value >= 0 ? value : null;
    }

    /// <summary>RN-CAT-14: "11/dez", "dez/12", "12/11/2026" ou "2026-11-12".</summary>
    [GeneratedRegex(@"^(\d{1,4}[/-](jan|fev|feb|mar|abr|apr|mai|may|jun|jul|ago|aug|set|sep|out|oct|nov|dez|dec)\.?([/-]\d{2,4})?|(jan|fev|feb|mar|abr|apr|mai|may|jun|jul|ago|aug|set|sep|out|oct|nov|dez|dec)\.?[/-]\d{2,4}|\d{1,2}[/-]\d{1,2}[/-]\d{2,4}|\d{4}-\d{2}-\d{2}.*)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ExcelDate();

    [LoggerMessage(Level = LogLevel.Information, Message = "Importação de produtos: empresa {TenantId}, prévia {DryRun}, novos {Created}, atualizados {Updated}, variações {Variants}, avisos {Warnings}, erros {Errors}, {ElapsedMs} ms")]
    private partial void LogImported(Guid tenantId, bool dryRun, int created, int updated, int variants, int warnings, int errors, double elapsedMs);

    [LoggerMessage(Level = LogLevel.Error, Message = "Importação de produtos: saldo inicial não gravado na empresa {TenantId} ({Reason})")]
    private partial void LogStockFailed(Exception? exception, Guid tenantId, string reason);

    private sealed class Columns(CsvTable t)
    {
        public int Name { get; } = t.Column("nome", "name");

        public int Sku { get; } = t.Column("sku", "modelo", "codigo");

        public int Price { get; } = t.Column("preco", "price");

        public int Cost { get; } = t.Column("custo", "cost");

        public int Description { get; } = t.Column("descricao", "description");

        public int Unit { get; } = t.Column("unidade", "unit");

        public int Category { get; } = t.Column("categoria", "category");

        public int Barcode { get; } = t.Column("codigo_barras", "codigo_de_barras", "ean", "barcode");

        public int Ncm { get; } = t.Column("ncm");

        public int Type { get; } = t.Column("tipo", "type");

        public int Size { get; } = t.Column("tamanho", "size");

        public int Color { get; } = t.Column("cor", "color");

        public int Stock { get; } = t.Column("estoque", "stock");

        public int Photos { get; } = t.Column("fotos", "photos");
    }

    private sealed class Row
    {
        public Row(CsvRow row, Columns c)
        {
            string? Cell(int index) => index >= 0 && index < row.Cells.Count && row.Cells[index].Length > 0 ? row.Cells[index] : null;
            Line = row.Line;
            Sku = Cell(c.Sku)?.ToUpperInvariant();
            Name = Cell(c.Name);
            PriceText = Cell(c.Price);
            Price = ParseNumber(PriceText);
            CostText = Cell(c.Cost);
            Cost = ParseNumber(CostText);
            StockText = Cell(c.Stock);
            Stock = ParseNumber(StockText);
            Description = Cell(c.Description);
            Unit = Cell(c.Unit);
            Category = Cell(c.Category);
            Barcode = Cell(c.Barcode);
            Ncm = Cell(c.Ncm);
            Type = Cell(c.Type)?.ToLowerInvariant();
            Size = Cell(c.Size);
            Color = Cell(c.Color);
            Photos = Cell(c.Photos);
        }

        public int Line { get; }

        public string? Sku { get; }

        public string? Name { get; }

        public string? PriceText { get; }

        public decimal? Price { get; }

        public string? CostText { get; }

        public decimal? Cost { get; }

        public string? StockText { get; }

        public decimal? Stock { get; }

        public string? Description { get; }

        public string? Unit { get; }

        public string? Category { get; }

        public string? Barcode { get; }

        public string? Ncm { get; }

        public string? Type { get; }

        public string? Size { get; }

        public string? Color { get; }

        public string? Photos { get; }

        public bool HasAttributes => Size is not null || Color is not null;
    }

    private sealed record ProductRows(string? Sku, List<Row> Rows)
    {
        public int Line => Rows[0].Line;

        public IReadOnlyList<string> Photos =>
            (First(r => r.Photos) ?? string.Empty).Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Distinct(StringComparer.OrdinalIgnoreCase).ToList();

        public string? First(Func<Row, string?> cell) => Rows.Select(cell).FirstOrDefault(v => v is not null);
    }

    private sealed record Applied(CatalogItem Item, bool IsNew, int NewVariants, List<InitialBalanceLine> Stock, int Photos, ImportPreviewItem Preview, Category? Category);

    /// <summary>Estado de uma importação: o que já existe na empresa e o relatório.</summary>
    private sealed class Run
    {
        private readonly Dictionary<string, Category> _categories;

        public Run(Guid tenantId, ImportItemsCommand request, IReadOnlyList<Category> categories)
        {
            TenantId = tenantId;
            Request = request;
            _categories = [];
            foreach (var category in categories)
            {
                _categories.TryAdd(category.Name.ToLowerInvariant(), category);
            }

            foreach (var (name, id) in request.Images ?? new Dictionary<string, Guid>())
            {
                Images.TryAdd(name.Trim(), id);
            }
        }

        private Run(Run other)
        {
            TenantId = other.TenantId;
            Request = other.Request;
            _categories = other._categories;
            Images = other.Images;
            Moved = other.Moved;
            WithPlainBalance = other.WithPlainBalance;
            NewCategories = other.NewCategories;
        }

        public Guid TenantId { get; }

        public ImportItemsCommand Request { get; }

        public Dictionary<string, Guid> Images { get; } = new(StringComparer.OrdinalIgnoreCase);

        public IReadOnlySet<(Guid ItemId, Guid? VariantId)> Moved { get; set; } = new HashSet<(Guid ItemId, Guid? VariantId)>();

        public IReadOnlySet<Guid> WithPlainBalance { get; set; } = new HashSet<Guid>();

        public HashSet<Category> NewCategories { get; } = [];

        public HashSet<ProductRows> Rejected { get; } = [];

        public List<ImportError> Errors { get; } = [];

        public List<ImportWarning> Warnings { get; } = [];

        /// <summary>Mesmo contexto, relatório à parte: a segunda aplicação não repete avisos.</summary>
        public Run Silent() => new(this);

        public void Warn(int line, string message) => Warnings.Add(new ImportWarning(line, message));

        public void Reject(ProductRows group, int line, string message)
        {
            Rejected.Add(group);
            Errors.Add(new ImportError(line, message));
        }

        /// <summary>Categoria pelo nome; a nova só é gravada se algum produto aceito a usar.</summary>
        public Result<Category>? FindOrCreateCategory(string? name)
        {
            if (name is null)
            {
                return null;
            }

            if (_categories.TryGetValue(name.ToLowerInvariant(), out var found))
            {
                return found;
            }

            var created = Category.Create(TenantId, name, null);
            if (created.IsSuccess)
            {
                _categories[name.ToLowerInvariant()] = created.Value;
                NewCategories.Add(created.Value);
            }

            return created;
        }
    }
}
