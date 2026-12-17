using System.Globalization;
using Mawi.Infrastructure.Documents;
using Mawi.Modules.Organization.Contracts;
using Mawi.Modules.ServiceOrders.Application;
using Mawi.Modules.ServiceOrders.Domain;

namespace Mawi.Modules.ServiceOrders.Infrastructure;

/// <summary>
/// Comprovante de entrada e relatório técnico da OS em A4 (gerador próprio, sem dependências — docs/10 §12).
/// O gerador só escreve texto e linhas: fotos e assinaturas aparecem como registro ("assinado por… em…").
/// </summary>
internal sealed class ServiceOrderDocuments : IServiceOrderDocuments
{
    private const double Left = 18;
    private const double Right = 192;
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");
    private static readonly TimeSpan Brt = TimeSpan.FromHours(-3);

    public byte[] Receipt(ServiceOrder order, CompanyProfile? company, IReadOnlyList<ChecklistTemplate> templates)
    {
        var doc = new Writer(company, $"COMPROVANTE DE ENTRADA — OS {order.Number}");
        doc.Section("Cliente");
        doc.Line($"{order.CustomerName}{(order.CustomerPhone is { } p ? $" · {Phone(p)}" : string.Empty)}");
        if (order.AssetLabel is { } asset)
        {
            doc.Line($"Equipamento: {asset}");
        }

        doc.Line($"Entrada: {order.OpenedAt.ToOffset(Brt):dd/MM/yyyy HH:mm}{(order.DueAt is { } due ? $" · Previsão: {due.ToOffset(Brt):dd/MM/yyyy}" : string.Empty)}");
        doc.Section("Relato do cliente");
        doc.Paragraph(order.Report);
        foreach (var c in order.Checklists.Where(c => c.Stage == ChecklistStage.Entry))
        {
            Checklist(doc, c, templates);
        }

        doc.Section("Termos");
        doc.Paragraph($"O orçamento será enviado para aprovação antes de qualquer serviço. Garantia de {order.WarrantyDays} dias nos serviços executados, contada da entrega. "
            + "Equipamentos não retirados após a conclusão podem ter cobrança de armazenagem, conforme aviso da loja.");
        doc.Signature(order.Checklists.Where(c => c.Stage == ChecklistStage.Entry).Select(c => (c.SignedBy, c.CompletedAt)).FirstOrDefault(x => x.SignedBy is not null), order.CustomerName);
        return doc.Bytes();
    }

    public byte[] TechnicalReport(ServiceOrder order, IReadOnlyList<ServiceVisit> visits, CompanyProfile? company, IReadOnlyList<ChecklistTemplate> templates)
    {
        var doc = new Writer(company, $"RELATÓRIO TÉCNICO — OS {order.Number}");
        doc.Section("Cliente e equipamento");
        doc.Line($"{order.CustomerName}{(order.CustomerPhone is { } p ? $" · {Phone(p)}" : string.Empty)}");
        if (order.AssetLabel is { } asset)
        {
            doc.Line(asset);
        }

        if (order.ServiceAddress is { } address)
        {
            doc.Line($"Local: {address}");
        }

        doc.Section("Relato e diagnóstico");
        doc.Paragraph(order.Report);
        if (order.Diagnosis is { } diagnosis)
        {
            doc.Paragraph($"Diagnóstico: {diagnosis}");
        }

        var executed = order.Items.Where(i => i.Status == ServiceOrderItemStatus.Approved).ToList();
        if (executed.Count > 0)
        {
            doc.Section("Serviços e peças");
            foreach (var i in executed)
            {
                doc.Row($"{i.Quantity.ToString("0.###", PtBr)} × {i.Description}{(i.Covered ? " (garantia)" : string.Empty)}", i.Total.ToString("C", PtBr));
            }
        }

        if (visits.Count > 0)
        {
            doc.Section("Visitas");
            foreach (var v in visits.OrderBy(v => v.StartAt))
            {
                var checkIn = v.CheckInAt is { } ci ? $"chegada {ci.ToOffset(Brt):dd/MM HH:mm}{Geo(v.CheckInLatitude, v.CheckInLongitude)}" : "sem check-in";
                var checkOut = v.CheckOutAt is { } co ? $" · saída {co.ToOffset(Brt):HH:mm}{Geo(v.CheckOutLatitude, v.CheckOutLongitude)}" : string.Empty;
                doc.Line($"{v.StartAt.ToOffset(Brt):dd/MM/yyyy HH:mm} — {Status(v.Status)} · {checkIn}{checkOut}");
                if (v.Notes is { } notes)
                {
                    doc.Paragraph($"Técnico: {notes}");
                }

                if (v.SignedBy is { } signed)
                {
                    doc.Line($"Assinado na tela por {signed}{(v.CheckOutAt is { } at ? $" em {at.ToOffset(Brt):dd/MM/yyyy HH:mm}" : string.Empty)}");
                }
            }
        }

        foreach (var c in order.Checklists)
        {
            Checklist(doc, c, templates);
        }

        var minutes = order.WorkedMinutes(order.CompletedAt ?? DateTimeOffset.UtcNow);
        if (minutes > 0)
        {
            doc.Section("Horas apontadas");
            doc.Line($"{minutes / 60}h{minutes % 60:00}min");
        }

        if (order.CompletedAt is { } done)
        {
            doc.Line($"Concluída em {done.ToOffset(Brt):dd/MM/yyyy HH:mm}{(order.WarrantyUntil is { } w ? $" · garantia até {w.ToOffset(Brt):dd/MM/yyyy}" : string.Empty)}");
        }

        return doc.Bytes();
    }

    private static void Checklist(Writer doc, ServiceOrderChecklist c, IReadOnlyList<ChecklistTemplate> templates)
    {
        var template = templates.FirstOrDefault(t => t.Id == c.TemplateId);
        doc.Section($"{c.Name} ({(c.Stage == ChecklistStage.Entry ? "entrada" : "saída")})");
        foreach (var f in template?.Fields ?? [])
        {
            if (!c.Answers.TryGetValue(f.Key, out var v))
            {
                continue;
            }

            var text = f.Type switch
            {
                ChecklistFieldType.YesNo => v switch { "yes" => "Sim", "no" => "Não", _ => "N/A" },
                ChecklistFieldType.Photo => $"{v.Split(',').Length} foto(s) anexada(s) na OS",
                ChecklistFieldType.Signature => $"assinado por {c.SignedBy ?? "cliente"}",
                ChecklistFieldType.Damage => string.Join(", ", v.Split(',').Select(Zone)),
                _ => v,
            };
            doc.Row(f.Label, text);
        }
    }

    private static string Zone(string z) => z switch
    {
        "front" => "frente",
        "rear" => "traseira",
        "left" => "lateral esquerda",
        "right" => "lateral direita",
        "top" => "teto/topo",
        "screen" => "tela",
        "back" => "tampa traseira",
        _ => "outra",
    };

    private static string Status(VisitStatus s) => s switch
    {
        VisitStatus.Done => "concluída",
        VisitStatus.InProgress => "em andamento",
        VisitStatus.Canceled => "cancelada",
        _ => "agendada",
    };

    private static string Geo(double? lat, double? lng) => lat is { } a && lng is { } b ? $" ({a.ToString("0.00000", CultureInfo.InvariantCulture)}, {b.ToString("0.00000", CultureInfo.InvariantCulture)})" : string.Empty;

    private static string Phone(string digits)
    {
        var d = digits.Length > 11 && digits.StartsWith("55", StringComparison.Ordinal) ? digits[2..] : digits;
        return d.Length == 11 ? $"({d[..2]}) {d[2..7]}-{d[7..]}" : d.Length == 10 ? $"({d[..2]}) {d[2..6]}-{d[6..]}" : digits;
    }

    /// <summary>Página A4 com cabeçalho da empresa, seções e quebra automática.</summary>
    private sealed class Writer
    {
        private readonly SimplePdf _pdf = new();
        private SimplePdf.PdfPage _page;
        private double _y;

        public Writer(CompanyProfile? company, string title)
        {
            _page = _pdf.AddPage(210, 297);
            _y = 22;
            _page.Text(Left, _y, SimplePdf.Fit(company?.Name ?? "Ordem de serviço", 100, 15, PdfFont.Bold), 15, PdfFont.Bold);
            _page.TextRight(Right, _y, title, 10.5, PdfFont.Bold);
            _y += 5.5;
            var contact = string.Join(" · ", new[] { company?.Phone, company?.Email, company?.AddressLine }.Where(x => !string.IsNullOrWhiteSpace(x)));
            if (contact.Length > 0)
            {
                _page.Text(Left, _y, SimplePdf.Fit(contact, Right - Left, 8.5), 8.5);
                _y += 4;
            }

            _page.Line(Left, _y, Right, _y, 1);
            _y += 7;
        }

        public void Section(string title)
        {
            Ensure(14);
            _y += 2;
            _page.Text(Left, _y, title, 10, PdfFont.Bold);
            _y += 1.8;
            _page.Line(Left, _y, Right, _y, 0.4);
            _y += 5;
        }

        public void Line(string text)
        {
            Ensure(6);
            _page.Text(Left, _y, SimplePdf.Fit(text, Right - Left, 9.5), 9.5);
            _y += 5;
        }

        public void Paragraph(string text)
        {
            foreach (var line in SimplePdf.Wrap(text.Replace('\n', ' '), Right - Left, 9.5, 30))
            {
                Line(line);
            }
        }

        public void Row(string label, string value)
        {
            Ensure(6);
            _page.Text(Left, _y, SimplePdf.Fit(label, 95, 9.5), 9.5);
            _page.TextRight(Right, _y, SimplePdf.Fit(value, 75, 9.5, PdfFont.Bold), 9.5, PdfFont.Bold);
            _y += 5;
        }

        public void Signature((string? SignedBy, DateTimeOffset At) signed, string customer)
        {
            Ensure(30);
            _y += 14;
            _page.Line(Left, _y, Left + 80, _y, 0.5);
            _y += 4.5;
            _page.Text(Left, _y, signed.SignedBy is { } who ? $"{who} — assinado na tela em {signed.At.ToOffset(Brt):dd/MM/yyyy HH:mm}" : customer, 8.5);
            _y += 5;
        }

        public byte[] Bytes() => _pdf.ToBytes();

        private void Ensure(double needed)
        {
            if (_y + needed <= 280)
            {
                return;
            }

            _page = _pdf.AddPage(210, 297);
            _y = 22;
        }
    }
}
