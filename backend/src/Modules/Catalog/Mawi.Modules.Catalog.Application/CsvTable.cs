using System.Text;
using Mawi.SharedKernel.Results;
using Mawi.SharedKernel.ValueObjects;

namespace Mawi.Modules.Catalog.Application;

/// <summary>Linha do arquivo com o número em que ela começa (para o relatório de erros).</summary>
internal sealed record CsvRow(int Line, IReadOnlyList<string> Cells);

/// <summary>CSV com cabeçalho, separador ; ou , e células entre aspas (CA-CAT-13).</summary>
internal sealed class CsvTable
{
    private readonly List<string> _header;

    private CsvTable(List<string> header, IReadOnlyList<CsvRow> rows)
    {
        _header = header;
        Rows = rows;
    }

    public IReadOnlyList<CsvRow> Rows { get; }

    /// <summary>Posição da primeira coluna com um destes nomes, ou -1.</summary>
    public int Column(params string[] names) => names.Select(n => _header.IndexOf(n)).FirstOrDefault(i => i >= 0, -1);

    public static Result<CsvTable> Parse(string? csv)
    {
        var text = (csv ?? string.Empty).TrimStart('\uFEFF').Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
        var firstLine = text.Split('\n').FirstOrDefault(l => !string.IsNullOrWhiteSpace(l)) ?? string.Empty;
        var separator = firstLine.Count(c => c == ';') >= firstLine.Count(c => c == ',') ? ';' : ',';

        var rows = new List<CsvRow>();
        var cells = new List<string>();
        var cell = new StringBuilder();
        var (line, startLine, quoted, quoteLine) = (1, 1, false, 0);

        void EndRow()
        {
            cells.Add(cell.ToString().Trim());
            cell.Clear();
            if (cells.Any(c => c.Length > 0))
            {
                rows.Add(new CsvRow(startLine, cells.ToList()));
            }

            cells.Clear();
        }

        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (quoted)
            {
                if (c == '"' && i + 1 < text.Length && text[i + 1] == '"')
                {
                    cell.Append('"');
                    i++;
                }
                else if (c == '"')
                {
                    quoted = false;
                }
                else
                {
                    line += c == '\n' ? 1 : 0;
                    cell.Append(c);
                }
            }
            else if (c == '"' && string.IsNullOrWhiteSpace(cell.ToString()))
            {
                // Aspas só abrem no começo da célula: TV 24" continua sendo texto.
                cell.Clear();
                quoted = true;
                quoteLine = line;
            }
            else if (c == separator)
            {
                cells.Add(cell.ToString().Trim());
                cell.Clear();
            }
            else if (c == '\n')
            {
                EndRow();
                line++;
                startLine = line;
            }
            else
            {
                cell.Append(c);
            }
        }

        if (quoted)
        {
            return Error.Validation("catalog.import.unclosed_quote", $"As aspas abertas na linha {quoteLine} não foram fechadas.");
        }

        EndRow();
        if (rows.Count < 2)
        {
            return Error.Validation("catalog.import.empty", "A planilha precisa de cabeçalho e pelo menos uma linha.");
        }

        var header = rows[0].Cells.Select(h => Normalize.RemoveDiacritics(h).ToLowerInvariant().Replace(' ', '_')).ToList();
        return new CsvTable(header, rows.Skip(1).ToList());
    }
}
