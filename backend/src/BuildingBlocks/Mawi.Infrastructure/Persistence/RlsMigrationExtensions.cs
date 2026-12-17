using Microsoft.EntityFrameworkCore.Migrations;

namespace Mawi.Infrastructure.Persistence;

/// <summary>
/// Helpers de migração para isolamento por tenant (docs/10-arquitetura.md §6.3).
/// Toda migração que cria tabela de negócio deve chamar <see cref="EnableTenantRls"/>.
/// </summary>
public static class RlsMigrationExtensions
{
    public const string AppRole = "mawi_app";

    /// <summary>Habilita e força RLS com a política padrão de isolamento por tenant.</summary>
    public static void EnableTenantRls(this MigrationBuilder migrationBuilder, string schema, string table, string tenantColumn = "tenant_id")
    {
        ArgumentNullException.ThrowIfNull(migrationBuilder);
        var qualified = $"\"{schema}\".\"{table}\"";
        migrationBuilder.Sql($"ALTER TABLE {qualified} ENABLE ROW LEVEL SECURITY;");
        migrationBuilder.Sql($"ALTER TABLE {qualified} FORCE ROW LEVEL SECURITY;");
        migrationBuilder.Sql($"DROP POLICY IF EXISTS tenant_isolation ON {qualified};");
        migrationBuilder.Sql(
            $"""
            CREATE POLICY tenant_isolation ON {qualified}
              USING ({tenantColumn} = NULLIF(current_setting('app.tenant_id', true), '')::uuid)
              WITH CHECK ({tenantColumn} = NULLIF(current_setting('app.tenant_id', true), '')::uuid);
            """);
    }

    /// <summary>Concede ao usuário da aplicação acesso DML ao schema do módulo (sem ser dono das tabelas).</summary>
    public static void GrantAppAccess(this MigrationBuilder migrationBuilder, string schema)
    {
        ArgumentNullException.ThrowIfNull(migrationBuilder);
        migrationBuilder.Sql(
            $"""
            DO $$
            BEGIN
              IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = '{AppRole}') THEN
                EXECUTE 'GRANT USAGE ON SCHEMA "{schema}" TO {AppRole}';
                EXECUTE 'GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA "{schema}" TO {AppRole}';
                EXECUTE 'GRANT USAGE, SELECT ON ALL SEQUENCES IN SCHEMA "{schema}" TO {AppRole}';
                EXECUTE 'ALTER DEFAULT PRIVILEGES IN SCHEMA "{schema}" GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO {AppRole}';
                EXECUTE 'ALTER DEFAULT PRIVILEGES IN SCHEMA "{schema}" GRANT USAGE, SELECT ON SEQUENCES TO {AppRole}';
              END IF;
            END $$;
            """);
    }
}
