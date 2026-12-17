using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Mawi.Application.Abstractions;

namespace Mawi.Infrastructure.MultiTenancy;

/// <summary>
/// Define <c>app.tenant_id</c> na sessão do PostgreSQL toda vez que uma conexão é aberta,
/// para que as políticas de Row-Level Security filtrem pelo tenant atual
/// (docs/10-arquitetura.md §6.3, camada 2). Sem tenant, grava vazio: a política não retorna linhas.
/// </summary>
public sealed class TenantConnectionInterceptor(ITenantContext tenantContext) : DbConnectionInterceptor
{
    public const string SettingName = "app.tenant_id";

    public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData)
    {
        using var command = CreateCommand(connection);
        command.ExecuteNonQuery();
    }

    public override async Task ConnectionOpenedAsync(
        DbConnection connection,
        ConnectionEndEventData eventData,
        CancellationToken cancellationToken = default)
    {
        await using var command = CreateCommand(connection);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private DbCommand CreateCommand(DbConnection connection)
    {
        var command = connection.CreateCommand();
        command.CommandText = $"SELECT set_config('{SettingName}', @tenant, false)";
        var parameter = command.CreateParameter();
        parameter.ParameterName = "tenant";
        parameter.Value = tenantContext.TenantId?.ToString() ?? string.Empty;
        command.Parameters.Add(parameter);
        return command;
    }
}
