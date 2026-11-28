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
