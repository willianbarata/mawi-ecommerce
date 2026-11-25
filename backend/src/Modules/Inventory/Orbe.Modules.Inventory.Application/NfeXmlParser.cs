using System.Globalization;
using System.Xml;
using System.Xml.Linq;
using Orbe.Modules.Inventory.Domain;
using Orbe.SharedKernel.Results;

namespace Orbe.Modules.Inventory.Application;

public sealed record NfeLot(string Number, decimal Quantity, DateOnly? ManufacturedOn, DateOnly? ExpiresOn);

public sealed record NfeItem(string Code, string? Barcode, string Description, string? Ncm, string? Unit, decimal Quantity, decimal UnitCost, IReadOnlyList<NfeLot> Lots);

public sealed record NfeDocument(string? AccessKey, string? Number, string? Series, DateTimeOffset? IssuedAt, string? SupplierDocument, string SupplierName, string? SupplierTradeName, decimal Freight, decimal OtherCosts, IReadOnlyList<NfeItem> Items);

/// <summary>
/// Leitura do XML da NF-e (modelo 55, layout 4.00) recebido do fornecedor — só o necessário para a entrada.
/// Aceita o procNFe (com protocolo) ou só a NFe. DTD proibida (XXE).
/// </summary>
public static class NfeXmlParser
{
    private static readonly XNamespace Ns = "http://www.portalfiscal.inf.br/nfe";

    public static Result<NfeDocument> Parse(string xml)
    {
        if (string.IsNullOrWhiteSpace(xml) || xml.Length > 5_000_000)
        {
            return InventoryErrors.InvalidXml;
        }

        XDocument doc;
        try
        {
            var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
            using var reader = XmlReader.Create(new StringReader(xml.TrimStart('﻿')), settings);
            doc = XDocument.Load(reader);
        }
        catch (XmlException)
        {
            return InventoryErrors.InvalidXml;
        }

        var inf = doc.Descendants(Ns + "infNFe").FirstOrDefault();
        if (inf is null)
        {
            return InventoryErrors.InvalidXml;
        }

        var ide = inf.Element(Ns + "ide");
        var emit = inf.Element(Ns + "emit");
        var total = inf.Element(Ns + "total")?.Element(Ns + "ICMSTot");
        var id = (string?)inf.Attribute("Id");
        var key = id is not null && id.StartsWith("NFe", StringComparison.Ordinal) ? id[3..] : null;
        key ??= doc.Descendants(Ns + "chNFe").FirstOrDefault()?.Value;

        var items = new List<NfeItem>();
        foreach (var det in inf.Elements(Ns + "det"))
        {
            var prod = det.Element(Ns + "prod");
            if (prod is null)
            {
                continue;
            }

            var quantity = Dec(prod, "qCom");
            var gross = Dec(prod, "vProd");
            var discount = Dec(prod, "vDesc");
            var unitCost = quantity == 0 ? Dec(prod, "vUnCom") : decimal.Round((gross - discount) / quantity, 4);
            var lots = prod.Elements(Ns + "rastro").Select(r => new NfeLot(
                Str(r, "nLote") ?? string.Empty,
                Dec(r, "qLote"),
                Date(Str(r, "dFab")),
                Date(Str(r, "dVal")))).Where(l => l.Number.Length > 0).ToList();
            items.Add(new NfeItem(
                Str(prod, "cProd") ?? string.Empty,
                Str(prod, "cEAN"),
                Str(prod, "xProd") ?? string.Empty,
                Str(prod, "NCM"),
                Str(prod, "uCom"),
                quantity,
                unitCost,
                lots));
        }

        if (items.Count == 0)
        {
            return InventoryErrors.InvalidXml;
        }

        // Impostos que viram custo para quem não recupera crédito (IPI, ICMS-ST) entram como outras despesas.
        var freight = total is null ? 0 : Dec(total, "vFrete") + Dec(total, "vSeg");
        var other = total is null ? 0 : Dec(total, "vOutro") + Dec(total, "vIPI") + Dec(total, "vST");
        var issued = DateTimeOffset.TryParse(Str(ide, "dhEmi"), CultureInfo.InvariantCulture, DateTimeStyles.None, out var at) ? at : (DateTimeOffset?)null;

        return new NfeDocument(
            key,
            Str(ide, "nNF"),
            Str(ide, "serie"),
            issued,
            Str(emit, "CNPJ") ?? Str(emit, "CPF"),
            Str(emit, "xNome") ?? "Fornecedor",
            Str(emit, "xFant"),
            freight,
            other,
            items);
    }

    private static string? Str(XElement? parent, string name)
    {
        var value = parent?.Element(Ns + name)?.Value.Trim();
        return string.IsNullOrEmpty(value) ? null : value;
    }

    private static decimal Dec(XElement parent, string name) =>
        decimal.TryParse(Str(parent, name), NumberStyles.Number, CultureInfo.InvariantCulture, out var d) ? d : 0;

    private static DateOnly? Date(string? value) =>
        DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;
}
