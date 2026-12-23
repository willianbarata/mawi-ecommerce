using System.Collections;
using System.Reflection;
using Mawi.Application.Abstractions;
using Mawi.Application.Pagination;
using Mawi.Modules.Catalog.Application;
using Mawi.Modules.Catalog.Domain;
using Mawi.Modules.Files.Contracts;
using Mawi.Modules.Inventory.Contracts;
using Mawi.SharedKernel.Results;
using Mawi.SharedKernel.Time;
using Microsoft.Extensions.Logging.Abstractions;

namespace Mawi.Modules.Catalog.UnitTests;

/// <summary>SPEC-CAT-001: regras da importação, sem banco. A gravação de verdade está em CatalogImportTests (integração).</summary>
public sealed class ItemImportTests
{
    private const string Header = "sku;nome;descricao;preco;custo;categoria;tamanho;cor;estoque;codigo_barras;fotos\n";

    private readonly World _w = new();

    private async Task<ImportResult> Import(string rows, bool dryRun = false, Dictionary<string, Guid>? images = null, bool publish = true)
    {
        var result = await _w.Handler().Handle(new ImportItemsCommand(rows.StartsWith("sku", StringComparison.Ordinal) || rows.StartsWith("nome", StringComparison.Ordinal) ? rows : Header + rows, dryRun, images, publish), default);
        result.IsSuccess.ShouldBeTrue(result.IsFailure ? result.Error.Message : null);
        return result.Value;
    }

    [Fact]
    public async Task CA_CAT_05_agrupa_as_linhas_do_sku_em_um_produto_com_tamanhos_e_saldo()
    {
        var r = await Import("MB05;Sandália;;44,90;;Sandálias;19/20;;2;;\nMB05;Sandália;;44,90;;Sandálias;23/24;;1;;\n");

        (r.Created, r.Variants, r.StockUnits, r.Errors.Count).ShouldBe((1, 2, 3m, 0));
        var item = _w.Items.ShouldHaveSingleItem();
        item.Variants.Select(v => v.Sku).ShouldBe(["MB05-19-20", "MB05-23-24"]);
        item.Variants.ShouldAllBe(v => v.Price == null);
        _w.Balance(item, "19/20").ShouldBe(2);
        _w.Balance(item, "23/24").ShouldBe(1);
        _w.Categories.ShouldHaveSingleItem().Name.ShouldBe("Sandálias");
    }

    [Fact]
    public async Task CA_CAT_06_tamanhos_parecidos_tem_sku_diferente()
    {
        await Import("MB05;S;;10;;;21/22;;;;\nMB05;S;;10;;;21/24;;;;\nMB05;S;;10;;;21-24;;;;\n");

        _w.Items.Single().Variants.Select(v => v.Sku).ShouldBe(["MB05-21-22", "MB05-21-24", "MB05-21-24-2"]);
    }

    [Fact]
    public async Task CA_CAT_07_previa_relata_e_nao_grava()
    {
        var r = await Import("A;Um;;10;;Nova;P;;2;;a.jpg|b.jpg\nA;Um;;12;;Nova;M;;1;;\nB;Dois;;x;;;P;;1;;\n", dryRun: true);

        (r.DryRun, r.Created, r.Variants, r.StockUnits, r.Photos).ShouldBe((true, 1, 2, 3m, 2));
        r.Errors.ShouldHaveSingleItem().Line.ShouldBe(4);
        var item = r.Items.ShouldHaveSingleItem();
        item.Photos.ShouldBe(["a.jpg", "b.jpg"]);
        item.Variants.Select(v => (v.Label, v.Price, v.Stock)).ShouldBe([("P", null, 2m), ("M", 12m, 1m)]);
        _w.Items.ShouldBeEmpty();
        _w.Categories.ShouldBeEmpty();
        _w.Stock.ShouldBeEmpty();
        _w.Saves.ShouldBe(0);
    }

    [Fact]
    public async Task CA_CAT_08_erro_em_um_tamanho_segura_o_modelo_inteiro()
    {
        var r = await Import("A;Um;;10;;SoDoA;P;;1;;\nA;Um;;abc;;SoDoA;M;;1;;\nA;Um;;10;;SoDoA;G;;1;;\nB;Dois;;10;;;P;;1;;\n");

        _w.Items.Select(i => i.Sku).ShouldBe(["B"]);
        r.Errors.ShouldHaveSingleItem().ShouldBe(new ImportError(3, "Preço inválido: 'abc'."));
        _w.Categories.ShouldBeEmpty("categoria só de produto rejeitado não é criada");
    }

    [Fact]
    public async Task CA_CAT_08_erro_ao_reimportar_nao_deixa_o_produto_pela_metade()
    {
        await Import("A;Um;;10;;;P;;;;\n");

        var r = await Import("A;Nome novo;;20;;;P;;;;\nA;Nome novo;;20;;;p;;;;\n");

        r.Errors.ShouldHaveSingleItem().Message.ShouldContain("repetido");
        (_w.Items.Single().Name, _w.Items.Single().Price).ShouldBe(("Um", 10m));
    }

    [Fact]
    public async Task CA_CAT_09_reimportar_nao_mexe_em_estoque_com_movimento_e_acrescenta_tamanho()
    {
        await Import("A;Um;;10;;;P;;2;;\n");
        var item = _w.Items.Single();
        _w.Stock[(item.Id, item.Variants[0].Id)] = 1; // vendeu 1

        var r = await Import("A;Um;;11;;;P;;2;;\nA;Um;;11;;;M;;4;;\n");

        (r.Created, r.Updated, r.Variants, r.StockUnits).ShouldBe((0, 1, 1, 4m));
        r.Warnings.ShouldHaveSingleItem().Line.ShouldBe(2);
        _w.Balance(_w.Items.Single(), "P").ShouldBe(1);
        _w.Balance(_w.Items.Single(), "M").ShouldBe(4);
        _w.Items.Single().Price.ShouldBe(11);
    }

    [Fact]
    public async Task CA_CAT_10_cria_so_as_combinacoes_do_arquivo()
    {
        await Import("A;Um;;10;;;19/20;Azul;1;;\nA;Um;;10;;;23/24;Rosa;1;;\n");

        _w.Items.Single().Variants.Select(v => v.Label).ShouldBe(["19/20 / Azul", "23/24 / Rosa"]);
    }

    [Fact]
    public async Task CA_CAT_11_foto_que_faltou_vira_aviso_e_a_ordem_e_a_do_arquivo()
    {
        var (a, c) = (_w.File(), _w.File());

        var r = await Import("A;Um;;10;;;;;;;a.jpg|b.jpg|C.JPG\n", images: new() { ["c.jpg"] = c, ["a.jpg"] = a });

        _w.Items.Single().Images.ShouldBe([a.ToString(), c.ToString()]);
        r.Photos.ShouldBe(2);
        r.Warnings.ShouldHaveSingleItem().Message.ShouldContain("b.jpg");
    }

    [Fact]
    public async Task RN_CAT_13_reimportar_so_troca_as_fotos_se_todas_vieram()
    {
        var (a, b) = (_w.File(), _w.File());
        await Import("A;Um;;10;;;;;;;a.jpg\n", images: new() { ["a.jpg"] = a });

        await Import("A;Um;;10;;;;;;;b.jpg|x.jpg\n", images: new() { ["b.jpg"] = b });
        _w.Items.Single().Images.ShouldBe([a.ToString()]);

        await Import("A;Um;;10;;;;;;;\n");
        _w.Items.Single().Images.ShouldBe([a.ToString()]);

        await Import("A;Um;;10;;;;;;;b.jpg\n", images: new() { ["b.jpg"] = b });
        _w.Items.Single().Images.ShouldBe([b.ToString()]);
    }

    [Fact]
    public async Task CA_CAT_13_aspas_com_separador_quebra_de_linha_e_aspas_dentro()
    {
        var r = await Import("A;\"Kit; 2 \"\"peças\"\"\";\"linha 1\nlinha 2\";10;;;;;;;\nB;TV 24\";;x;;;;;;;\n");

        _w.Items.Single().Name.ShouldBe("Kit; 2 \"peças\"");
        _w.Items.Single().Description.ShouldBe("linha 1\nlinha 2");
        r.Errors.ShouldHaveSingleItem().Line.ShouldBe(4);
    }

    [Fact]
    public async Task CA_CAT_14_foto_desconhecida_rejeita_so_o_produto_dela()
    {
        var r = await Import("A;Um;;10;;;;;;;a.jpg\nB;Dois;;10;;;;;;;b.jpg\n", images: new() { ["a.jpg"] = _w.File(), ["b.jpg"] = Guid.NewGuid() });

        _w.Items.Select(i => i.Sku).ShouldBe(["A"]);
        r.Errors.ShouldHaveSingleItem().Line.ShouldBe(3);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CA_CAT_15_sem_permissao_de_estoque_nada_e_gravado(bool dryRun)
    {
        _w.CanWriteStock = false;

        var denied = await _w.Handler().Handle(new ImportItemsCommand(Header + "A;Um;;10;;;P;;1;;\n", dryRun), default);
        denied.Error.Type.ShouldBe(ErrorType.Forbidden);
        _w.Items.ShouldBeEmpty();

        (await Import("A;Um;;10;;;P;;;;\n")).Created.ShouldBe(1);
    }

    [Fact]
    public async Task CA_CAT_16_arquivo_da_mawi_baby()
    {
        using var stream = typeof(ItemImportTests).Assembly.GetManifestResourceStream("mawi-baby.csv")!;
        using var reader = new StreamReader(stream);

        var r = await Import(await reader.ReadToEndAsync());

        r.Errors.ShouldBeEmpty();
        (r.Created, r.Variants, r.StockUnits).ShouldBe((35, 48, 67m));
        _w.Stock.Values.Sum().ShouldBe(67);
        _w.Categories.Count.ShouldBe(5);
    }

    [Theory]
    [InlineData("11/dez")]
    [InlineData("dez/26")]
    [InlineData("12/11/2026")]
    [InlineData("2026-11-12 00:00:00")]
    public async Task RN_CAT_14_tamanho_que_virou_data_e_erro(string size)
    {
        var r = await Import($"A;Um;;10;;;{size};;1;;\n");

        r.Errors.ShouldHaveSingleItem().Message.ShouldContain("Excel");
        _w.Items.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("19/20")]
    [InlineData("11/12")]
    [InlineData("P")]
    [InlineData("0-3 meses")]
    [InlineData("10/marrom")]
    public async Task RN_CAT_14_numeracao_normal_nao_e_confundida_com_data(string size)
    {
        var r = await Import($"A;Um;;10;;;{size};;1;;\n");

        r.Created.ShouldBe(1);
    }

    [Fact]
    public async Task RN_CAT_10_preco_diferente_fica_na_variacao()
    {
        await Import("A;Um;;44,90;;;P;;;;\nA;Um;;R$ 1.049,90;;;M;;;;\n");

        var item = _w.Items.Single();
        item.Price.ShouldBe(44.90m);
        item.Variants.Select(v => v.Price).ShouldBe([null, 1049.90m]);
    }

    [Fact]
    public async Task RN_INV_09_produto_com_saldo_sem_tamanho_nao_recebe_tamanhos()
    {
        await Import("A;Um;;10;;;;;5;;\n");

        var r = await Import("A;Um;;10;;;P;;5;;\n");

        r.Errors.ShouldHaveSingleItem().Message.ShouldContain("Ajuste");
        _w.Items.Single().Variants.ShouldBeEmpty();
    }

    [Fact]
    public async Task Falha_do_estoque_avisa_e_reimportar_completa()
    {
        _w.StockFails = true;
        var first = await Import("A;Um;;10;;;P;;2;;\n");
        (first.Created, first.StockUnits).ShouldBe((1, 0m));
        first.Warnings.ShouldHaveSingleItem().Message.ShouldContain("de novo");

        _w.StockFails = false;
        var second = await Import("A;Um;;10;;;P;;2;;\n");
        (second.Created, second.Updated, second.Variants, second.StockUnits).ShouldBe((0, 1, 0, 2m));
        second.Warnings.ShouldBeEmpty();
    }

    [Fact]
    public async Task Sem_publicar_o_novo_vira_rascunho_e_o_existente_nao_muda()
    {
        await Import("A;Um;;10;;;;;;;\n");
        await Import("A;Um;;10;;;;;;;\nB;Dois;;10;;;;;;;\n", publish: false);

        _w.Items.Select(i => i.Status).ShouldBe([ItemStatus.Active, ItemStatus.Draft]);
    }

    [Theory]
    [InlineData(";Um;;10;;;P;;1;;\n", "SKU")]
    [InlineData("A;Um;;10;;;P;;1;;\nA;Um;;10;;;;;1;;\n", "Falta o tamanho")]
    [InlineData("A;Um;;10;;;P;Azul;1;;\nA;Um;;10;;;M;;1;;\n", "mesmas colunas")]
    [InlineData("A;Um;;10;;;P;;-1;;\n", "Estoque inválido")]
    [InlineData("A;Um;;10;;;P;;1,5;;\n", "unidade inteira")]
    [InlineData("A;Um;;10;;;P;;1;7,89E+12;\n", "Código de barras")]
    [InlineData("A;Um;;10;;;P;;1;789;\nA;Um;;10;;;M;;1;789;\n", "repetido")]
    [InlineData("A;Um;;10;;;;;1;;\nA;Um;;10;;;;;1;;\n", "repetido")]
    public async Task Linhas_invalidas_explicam_o_motivo(string rows, string expected)
    {
        var r = await Import(rows);

        r.Errors.ShouldContain(e => e.Message.Contains(expected, StringComparison.Ordinal));
        _w.Items.ShouldBeEmpty();
    }

    [Fact]
    public async Task CA_CAT_04_formato_antigo_grava_a_primeira_e_relata_o_sku_repetido()
    {
        var r = await Import("nome;sku;preco\nUm;A;10\nDois;A;20\nSem sku;;5\nSem sku;;5\n");

        (r.Created, r.StockUnits).ShouldBe((3, 0m));
        r.Errors.ShouldHaveSingleItem().ShouldBe(new ImportError(3, "SKU A repetido na planilha."));
    }

    [Fact]
    public void Faixas_de_numeracao_ficam_em_ordem()
    {
        SizeOrder.Sort(["25/26", "19/20", "23", "21/22"]).ShouldBe(["19/20", "21/22", "23", "25/26"]);
    }

    private sealed class World : ITenantContext, ICurrentUser, IClock, IInventoryService, IFileQueries
    {
        private readonly HashSet<Guid> _files = [];
        private readonly Repository _repository;

        public World() => _repository = new Repository(this);

        public List<CatalogItem> Items { get; } = [];

        public List<Category> Categories { get; } = [];

        public Dictionary<(Guid, Guid?), decimal> Stock { get; } = [];

        public int Saves { get; set; }

        public bool CanWriteStock { get; set; } = true;

        public bool StockFails { get; set; }

        public Guid? TenantId { get; } = Guid.CreateVersion7();

        public Guid? EstablishmentId => null;

        public Guid? UserId => null;

        public DateTimeOffset UtcNow => new(2026, 12, 23, 12, 0, 0, TimeSpan.Zero);

        public ImportItemsHandler Handler() => new(this, _repository, this, new ItemImageResolver(this), this, this, NullLogger<ImportItemsHandler>.Instance);

        public Guid File()
        {
            var id = Guid.CreateVersion7();
            _files.Add(id);
            return id;
        }

        public decimal Balance(CatalogItem item, string label) => Stock[(item.Id, item.Variants.Single(v => v.Label == label).Id)];

        public bool HasPermission(string permission) => permission != InventoryPermissions.StockWrite || CanWriteStock;

        public Task<IReadOnlyList<FileSummary>> GetAsync(IEnumerable<Guid> fileIds, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<FileSummary>>(fileIds.Where(_files.Contains).Select(id => new FileSummary(id, "catalog_image", "f.jpg", "image/jpeg", 1, true, null, [])).ToList());

        public Task<IReadOnlyList<StockLevel>> GetLevelsAsync(IEnumerable<(Guid ItemId, Guid? VariantId)> items, Guid? locationId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<StockLevel>>(items.Where(i => Stock.ContainsKey(i)).Select(i => new StockLevel(i.ItemId, i.VariantId, Guid.Empty, Stock[i], 0, Stock[i])).ToList());

        public Task<IReadOnlySet<(Guid ItemId, Guid? VariantId)>> WithMovementsAsync(IReadOnlyCollection<Guid> itemIds, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlySet<(Guid ItemId, Guid? VariantId)>>(Stock.Keys.Where(k => itemIds.Contains(k.Item1)).ToHashSet());

        public Task<Result<decimal>> SetInitialBalancesAsync(IReadOnlyList<InitialBalanceLine> lines, CancellationToken cancellationToken)
        {
            if (StockFails)
            {
                throw new InvalidOperationException("banco fora do ar");
            }

            foreach (var line in lines)
            {
                Stock.Add((line.ItemId, line.VariantId), line.Quantity);
            }

            return Task.FromResult<Result<decimal>>(lines.Sum(l => l.Quantity));
        }

        public Task<Result> IssueAsync(Guid? locationId, IReadOnlyList<StockRequestLine> lines, string documentType, Guid documentId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<Result> ReturnAsync(Guid? locationId, IReadOnlyList<StockRequestLine> lines, string documentType, Guid documentId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<Result> ReserveAsync(Guid? locationId, IReadOnlyList<StockRequestLine> lines, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task ReleaseAsync(Guid? locationId, IReadOnlyList<StockRequestLine> lines, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    /// <summary>Repositório em memória que respeita o rastreio: sem <c>track</c>, devolve cópias que nunca são gravadas.</summary>
    private sealed class Repository(World world) : ICatalogRepository
    {
        private readonly List<CatalogItem> _added = [];
        private readonly List<Category> _addedCategories = [];

        public Task<IReadOnlyList<CatalogItem>> GetItemsBySkuAsync(IReadOnlyCollection<string> skus, bool track, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<CatalogItem>>(world.Items.Where(i => i.Sku is not null && skus.Contains(i.Sku)).Select(i => track ? i : (CatalogItem)Copy(i)).ToList());

        public Task<bool> BarcodeExistsAsync(IEnumerable<string> barcodes, Guid? exceptItemId, CancellationToken cancellationToken) =>
            Task.FromResult(world.Items.Any(i => i.Id != exceptItemId && i.Barcodes.Concat(i.Variants.Select(v => v.Barcode)).Any(b => b is not null && barcodes.Contains(b))));

        public Task<IReadOnlyList<Category>> GetCategoriesAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<Category>>(world.Categories.ToList());

        public void AddItem(CatalogItem item) => _added.Add(item);

        public void AddCategory(Category category) => _addedCategories.Add(category);

        public Task SaveChangesAsync(CancellationToken cancellationToken)
        {
            world.Saves++;
            world.Items.AddRange(_added);
            world.Categories.AddRange(_addedCategories);
            _added.Clear();
            _addedCategories.Clear();
            return Task.CompletedTask;
        }

        public Task<CatalogItem?> GetItemAsync(Guid id, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<CatalogItem?> GetItemBySlugAsync(string slug, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<bool> SkuExistsAsync(string sku, Guid? exceptItemId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<PagedResult<CatalogItem>> SearchAsync(ItemSearchFilter filter, PageRequest page, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IReadOnlyList<CatalogItem>> GetItemsAsync(IEnumerable<Guid> ids, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<Category?> GetCategoryAsync(Guid id, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IReadOnlyList<Brand>> GetBrandsAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

        public void AddBrand(Brand brand) => throw new NotSupportedException();

        public Task<IReadOnlyList<ModifierGroup>> GetModifierGroupsAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<ModifierGroup?> GetModifierGroupAsync(Guid id, CancellationToken cancellationToken) => throw new NotSupportedException();

        public void AddModifierGroup(ModifierGroup group) => throw new NotSupportedException();

        private static object Copy(object source)
        {
            var clone = typeof(object).GetMethod("MemberwiseClone", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(source, null)!;
            for (var type = source.GetType(); type is not null; type = type.BaseType)
            {
                foreach (var field in type.GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                {
                    if (field.GetValue(source) is IList list and not Array)
                    {
                        var copy = (IList)Activator.CreateInstance(list.GetType())!;
                        foreach (var element in list)
                        {
                            copy.Add(element is Variant ? Copy(element) : element);
                        }

                        field.SetValue(clone, copy);
                    }
                }
            }

            return clone;
        }
    }
}
