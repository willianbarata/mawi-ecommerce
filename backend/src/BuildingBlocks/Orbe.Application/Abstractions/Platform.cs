namespace Orbe.Application.Abstractions;

/// <summary>
/// Verifica se um módulo comercial está contratado pelo tenant atual (docs/10-arquitetura.md §6.4).
/// Implementação real no módulo Platform; até lá, a padrão libera todos.
/// </summary>
public interface IModuleAccess
{
    Task<bool> IsEnabledAsync(string moduleCode, CancellationToken cancellationToken = default);

    /// <summary>Códigos dos módulos ativos do tenant atual ("*" = todos).</summary>
    Task<IReadOnlyCollection<string>> GetEnabledAsync(CancellationToken cancellationToken = default);
}

/// <summary>Nomes e dados básicos dos tenants (implementado pelo módulo Platform).</summary>
public interface ITenantDirectory
{
    Task<IReadOnlyDictionary<Guid, string>> GetNamesAsync(IEnumerable<Guid> tenantIds, CancellationToken cancellationToken = default);
}

/// <summary>Resolve o tenant a partir do host público (loja/cardápio/agenda).</summary>
public interface ITenantHostResolver
{
    Task<Guid?> ResolveAsync(string host, CancellationToken cancellationToken = default);
}

/// <summary>Envia notificações em tempo real (SignalR) para os grupos de um tenant.</summary>
public interface IRealtimeNotifier
{
    Task SendToTenantAsync(Guid tenantId, string channel, string method, object payload, CancellationToken cancellationToken = default);

    Task SendToEstablishmentAsync(Guid tenantId, Guid establishmentId, string channel, string method, object payload, CancellationToken cancellationToken = default);
}

/// <summary>Armazenamento de arquivos (S3 compatível) com URLs pré-assinadas.</summary>
public interface IFileStorage
{
    Task<Uri> GetUploadUrlAsync(string key, string contentType, TimeSpan validity, CancellationToken cancellationToken = default);

    Task<Uri> GetDownloadUrlAsync(string key, TimeSpan validity, CancellationToken cancellationToken = default);

    Task DeleteAsync(string key, CancellationToken cancellationToken = default);

    /// <summary>Tamanho do objeto já enviado, ou null se não existe (confirmação do upload pré-assinado).</summary>
    Task<long?> GetSizeAsync(string key, CancellationToken cancellationToken = default);

    /// <summary>Lê o objeto inteiro (processamento de imagem). Recusa objetos maiores que <paramref name="maxBytes"/>.</summary>
    Task<byte[]?> ReadAsync(string key, long maxBytes, CancellationToken cancellationToken = default);

    Task WriteAsync(string key, byte[] content, string contentType, CancellationToken cancellationToken = default);
}

/// <summary>
/// Verifica se o tenant atual pode acessar/alterar dados (régua de inadimplência — RN-PLT-02).
/// Retorna o erro a devolver ou null quando liberado. Implementado pelo módulo Platform.
/// </summary>
public interface ITenantAccessGuard
{
    Task<Orbe.SharedKernel.Results.Error?> CheckAsync(Guid tenantId, bool isWrite, CancellationToken cancellationToken = default);
}

/// <summary>
/// Trilha de auditoria imutável (docs/20 §20.12): login, troca de permissão, cancelamentos,
/// descontos acima do limite, abertura de gaveta, exportação de dados. Grava em transação própria.
/// </summary>
public interface IAuditLog
{
    Task RecordAsync(string action, string entityType, string? entityId, string summary, object? data = null, CancellationToken cancellationToken = default);
}
