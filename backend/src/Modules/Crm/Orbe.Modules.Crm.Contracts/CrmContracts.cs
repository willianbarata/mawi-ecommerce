namespace Orbe.Modules.Crm.Contracts;

public static class CrmModuleInfo
{
    public const string Code = "crm";
    public const string Schema = "crm";
}

/// <summary>Permissões do CRM (docs/21): relacionamento e vendas consultivas.</summary>
public static class CrmPermissions
{
    /// <summary>Ficha 360, funil, contatos, atividades, segmentos, NPS e extrato de fidelidade.</summary>
    public const string Read = "crm.crm.read";

    /// <summary>Criar e mover negócios, converter contatos, registrar atividades e resgatar fidelidade.</summary>
    public const string Write = "crm.crm.write";

    /// <summary>Segmentos e campanhas de marketing.</summary>
    public const string Campaigns = "crm.campaigns.manage";

    /// <summary>Funis, programa de fidelidade, cartões de selos e configurações.</summary>
    public const string Settings = "crm.settings.manage";
}
