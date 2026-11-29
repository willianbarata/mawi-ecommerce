namespace Orbe.Modules.Pos.Contracts;

public static class PosModuleInfo
{
    public const string Code = "pos";
    public const string Schema = "pos";
}

/// <summary>Permissões do PDV (o papel Caixa tem pos.*).</summary>
public static class PosPermissions
{
    public const string TerminalsManage = "pos.terminals.manage";
    public const string SalesWrite = "pos.sales.write";
    public const string SalesCancel = "pos.sales.cancel";
    public const string CashManage = "pos.cash.manage";

    /// <summary>Supervisor: desconto acima do limite e sangria acima do limite (autorização por PIN).</summary>
    public const string Supervise = "pos.cash.supervise";

    public const string ReportsRead = "pos.reports.read";
}

/// <summary>Cabeçalho com a chave do aparelho pareado (gerada no pareamento, guardada só no aparelho).</summary>
public static class PosHeaders
{
    public const string DeviceKey = "X-Pos-Device";
    public const string AgentKey = "X-Agent-Key";
}

/// <summary>Linha de impressão para outros módulos (comanda de cozinha, via do entregador): texto, linha, qr, feed, cut.</summary>
public sealed record PosPrintLine(string Type, string? Text = null, string Align = "left", bool Bold = false, int Size = 1);

/// <summary>Fila de impressão de um caixa, atendida pelo agente de impressão (F8-BE-06: comanda por praça).</summary>
public interface IPosPrintQueue
{
    /// <summary>Enfileira no caixa; false quando o caixa não existe nesta empresa.</summary>
    Task<bool> EnqueueAsync(Guid terminalId, string title, IReadOnlyList<PosPrintLine> lines, CancellationToken cancellationToken);
}
