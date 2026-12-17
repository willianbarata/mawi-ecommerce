using System.Globalization;
using System.Text;
using Mawi.Application.Abstractions;
using Mawi.Application.Events;
using Mawi.Application.Messaging;
using Mawi.Modules.Customers.Contracts;
using Mawi.Modules.Customers.Domain;
using Mawi.SharedKernel.Results;
using Mawi.SharedKernel.ValueObjects;

namespace Mawi.Modules.Customers.Application;

// ---------- Importação de clientes (F2-FE-11, docs/20 §20.6: POST /customers/import) ----------

public sealed record CustomerImportError(int Line, string Message);

public sealed record CustomerImportResult(bool DryRun, int Total, int Created, int Skipped, IReadOnlyList<CustomerImportError> Errors);

/// <summary>
/// Importa CSV (separador ; ou ,; aspas para textos com separador) com cabeçalho. Só "nome" é obrigatório.
/// Colunas: nome, tipo (pf/pj), documento, celular, telefone, email, nascimento (dd/mm/aaaa), apelido,
/// etiquetas (separadas por |), observacoes, cep, rua, numero, complemento, bairro, cidade, uf.
/// RN-CUS-02: documento repetido (no banco ou na planilha) é recusado; celular/e-mail repetido é pulado,
/// a menos que <paramref name="AllowDuplicates"/>. Com <paramref name="DryRun"/> nada é gravado (pré-visualização).
/// Importar não concede consentimento de marketing (LGPD): ele é registrado pelo titular.
/// </summary>
public sealed record ImportCustomersCommand(string Csv, bool DryRun = false, bool AllowDuplicates = false) : ICommand<CustomerImportResult>;

internal sealed class ImportCustomersHandler(ITenantContext tenant, ICustomerRepository repository, IEventBus bus)
    : ICommandHandler<ImportCustomersCommand, CustomerImportResult>
{
    public const int MaxLines = 5_000;

    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    public async Task<Result<CustomerImportResult>> Handle(ImportCustomersCommand request, CancellationToken cancellationToken)
    {
        var rows = CsvReader.Read(request.Csv ?? string.Empty);
        if (rows.Count < 2)
        {
            return Error.Validation("customers.import.empty", "A planilha precisa de cabeçalho e pelo menos uma linha.");
        }

        if (rows.Count > MaxLines + 1)
        {
            return Error.Validation("customers.import.too_large", $"Importe no máximo {MaxLines} clientes por vez.");
        }

        var header = rows[0].Cells.Select(h => Normalize.RemoveDiacritics(h.Trim().ToLowerInvariant()).Replace(' ', '_')).ToList();
        int Col(params string[] names) => header.FindIndex(names.Contains);
        var c = new
        {
            Name = Col("nome", "name", "razao_social"),
            Type = Col("tipo", "type", "pessoa"),
            Document = Col("documento", "cpf_cnpj", "cpf", "cnpj", "document"),
            Phone = Col("celular", "whatsapp", "mobile", "phone"),
            SecondaryPhone = Col("telefone", "fone", "telefone_fixo"),
            Email = Col("email", "e-mail"),
            BirthDate = Col("nascimento", "data_nascimento", "aniversario"),
            Nickname = Col("apelido", "nome_fantasia", "nickname"),
            Tags = Col("etiquetas", "tags"),
            Notes = Col("observacoes", "observacao", "obs", "notes"),
            ZipCode = Col("cep"),
            Street = Col("rua", "logradouro", "endereco"),
            Number = Col("numero", "nro"),
            Complement = Col("complemento"),
            District = Col("bairro"),
            City = Col("cidade", "municipio"),
            State = Col("uf", "estado"),
        };
        if (c.Name < 0)
        {
            return Error.Validation("customers.import.missing_columns", "A planilha precisa da coluna 'nome'.");
        }

        var tenantId = tenant.RequireTenantId();
        var seenDocuments = new HashSet<string>();
        var seenContacts = new HashSet<string>();
        var errors = new List<CustomerImportError>();
        var created = 0;
        var skipped = 0;

        foreach (var row in rows.Skip(1))
        {
            string? Cell(int index) => index >= 0 && index < row.Cells.Count && !string.IsNullOrWhiteSpace(row.Cells[index]) ? row.Cells[index].Trim() : null;

            var document = Cell(c.Document);
            var type = ParseType(Cell(c.Type), document);
            var customer = Customer.Create(tenantId, type, Cell(c.Name) ?? string.Empty);
            if (customer.IsFailure)
            {
                errors.Add(new CustomerImportError(row.Line, customer.Error.Message));
                continue;
            }

            DateOnly? birthDate = null;
            if (Cell(c.BirthDate) is { } birthText)
            {
                if (!DateOnly.TryParseExact(birthText, ["dd/MM/yyyy", "d/M/yyyy", "yyyy-MM-dd"], PtBr, DateTimeStyles.None, out var parsed))
                {
                    errors.Add(new CustomerImportError(row.Line, $"Data de nascimento inválida: '{birthText}' (use dd/mm/aaaa)."));
                    continue;
                }

                birthDate = parsed;
            }

            var value = customer.Value;
            var profile = value.UpdateProfile(type, Cell(c.Name)!, Cell(c.Nickname), document, null, birthDate, Cell(c.Phone), Cell(c.SecondaryPhone), Cell(c.Email), Cell(c.Notes), "import");
            if (profile.IsFailure)
            {
                errors.Add(new CustomerImportError(row.Line, profile.Error.Message));
                continue;
            }

            if (Cell(c.Tags) is { } tags)
            {
                value.SetTags(tags.Split(['|', ','], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
            }

            if (Cell(c.ZipCode) is { } zip)
            {
                var address = Address.Create(zip, Cell(c.Street) ?? string.Empty, Cell(c.Number) ?? "S/N", Cell(c.District) ?? string.Empty, Cell(c.City) ?? string.Empty, Cell(c.State) ?? string.Empty, Cell(c.Complement), null);
                if (address.IsFailure)
                {
                    errors.Add(new CustomerImportError(row.Line, $"Endereço: {address.Error.Message}"));
                    continue;
                }

                value.AddAddress("Principal", address.Value, true);
            }

            // RN-CUS-02 dentro da própria planilha.
            if (value.Document is { } doc && !seenDocuments.Add(doc))
            {
                errors.Add(new CustomerImportError(row.Line, "Documento repetido na planilha."));
                continue;
            }

            var contacts = new[] { value.Phone, value.Email }.Where(x => x is not null).Select(x => x!).ToList();
            if (!request.AllowDuplicates && contacts.Any(x => seenContacts.Contains(x)))
            {
                skipped++;
                errors.Add(new CustomerImportError(row.Line, "Celular ou e-mail repetido na planilha: linha pulada."));
                continue;
            }

            // RN-CUS-02 contra o cadastro existente.
            var duplicates = await repository.FindDuplicatesAsync(value.Document, value.Phone, value.Email, null, cancellationToken);
            if (value.Document is not null && duplicates.Any(d => d.Document == value.Document))
            {
                errors.Add(new CustomerImportError(row.Line, $"Já existe cliente com este documento: {duplicates.First(d => d.Document == value.Document).Name}."));
                continue;
            }

            if (duplicates.Count > 0 && !request.AllowDuplicates)
            {
                skipped++;
                errors.Add(new CustomerImportError(row.Line, $"Possível duplicado de {duplicates[0].Name} (mesmo celular ou e-mail): linha pulada."));
                continue;
            }

            contacts.ForEach(x => seenContacts.Add(x));
            created++;
            if (!request.DryRun)
            {
                repository.Add(value);
                bus.Publish(new CustomerCreatedIntegrationEvent(value.TenantId, value.Id, value.Name));
            }
        }

        if (!request.DryRun && created > 0)
        {
            await repository.SaveChangesAsync(cancellationToken);
        }

        return new CustomerImportResult(request.DryRun, rows.Count - 1, created, skipped, errors);
    }

    private static PersonType ParseType(string? text, string? document)
    {
        var t = Normalize.RemoveDiacritics(text?.Trim().ToLowerInvariant() ?? string.Empty);
        if (t is "pj" or "juridica" or "empresa" or "company")
        {
            return PersonType.Company;
        }

        if (t is "pf" or "fisica" or "individual")
        {
            return PersonType.Individual;
        }

        // Sem tipo: CNPJ (14 caracteres, inclusive o alfanumérico) é empresa.
        var compact = document is null ? 0 : document.Count(char.IsLetterOrDigit);
        return compact == 14 ? PersonType.Company : PersonType.Individual;
    }
}

/// <summary>Leitor de CSV com aspas ("texto; com separador", "" = aspas) e detecção de ; ou ,.</summary>
internal static class CsvReader
{
    public sealed record Row(int Line, IReadOnlyList<string> Cells);

    public static IReadOnlyList<Row> Read(string csv)
    {
        var text = csv.TrimStart('﻿').Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
        var firstLine = text.Split('\n', 2)[0];
        var separator = firstLine.Count(ch => ch == ';') >= firstLine.Count(ch => ch == ',') ? ';' : ',';

        var rows = new List<Row>();
        var cells = new List<string>();
        var cell = new StringBuilder();
        var quoted = false;
        var line = 1;
        var rowStart = 1;

        void EndRow()
        {
            cells.Add(cell.ToString());
            cell.Clear();
            if (cells.Any(x => !string.IsNullOrWhiteSpace(x)))
            {
                rows.Add(new Row(rowStart, [.. cells]));
            }

            cells = [];
        }

        for (var i = 0; i < text.Length; i++)
        {
            var ch = text[i];
            if (quoted)
            {
                if (ch == '"' && i + 1 < text.Length && text[i + 1] == '"')
                {
                    cell.Append('"');
                    i++;
                }
                else if (ch == '"')
                {
                    quoted = false;
                }
                else
                {
                    if (ch == '\n')
                    {
                        line++;
                    }

                    cell.Append(ch);
                }
            }
            else if (ch == '"' && cell.Length == 0)
            {
                quoted = true;
            }
            else if (ch == separator)
            {
                cells.Add(cell.ToString());
                cell.Clear();
            }
            else if (ch == '\n')
            {
                EndRow();
                line++;
                rowStart = line;
            }
            else
            {
                cell.Append(ch);
            }
        }

        EndRow();
        return rows;
    }
}
