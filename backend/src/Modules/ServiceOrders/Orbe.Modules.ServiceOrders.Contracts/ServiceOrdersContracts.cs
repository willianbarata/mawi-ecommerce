namespace Orbe.Modules.ServiceOrders.Contracts;

public static class ServiceOrdersModuleInfo
{
    public const string Code = "serviceorders";
    public const string Schema = "serviceorders";
}

/// <summary>Permissões da Ordem de Serviço (docs/34): atendimento/técnico (orders.*) e configuração (tipos de OS).</summary>
public static class ServiceOrdersPermissions
{
    public const string OrdersRead = "serviceorders.orders.read";

    /// <summary>Abrir, diagnosticar, orçar, registrar aprovação, executar, entregar e cancelar.</summary>
    public const string OrdersWrite = "serviceorders.orders.write";

    /// <summary>Tipos de OS (aprovação, prazo e garantia padrão).</summary>
    public const string SettingsManage = "serviceorders.settings.manage";

    /// <summary>App do técnico: agenda e OS em que é o responsável ou tem visita (papel Técnico: serviceorders.own.*).</summary>
    public const string OwnRead = "serviceorders.own.read";

    /// <summary>App do técnico: check-in/out, checklist, peça usada, horas e etapa de execução nas próprias OS.</summary>
    public const string OwnWrite = "serviceorders.own.write";
}
