'use client';

import Button from '@mui/material/Button';
import Chip from '@mui/material/Chip';
import Snackbar from '@mui/material/Snackbar';
import Stack from '@mui/material/Stack';
import {
  ApiError,
  okData,
  useConsoleSearchTenants,
  useGetPlatformCatalog,
  type ConsoleTenantDto,
} from '@orbe/api-client';
import { EmptyState, PageContainer, PageHeader, ResponsiveList, SearchField, StatusChip } from '@orbe/ui';
import { formatDate, formatMoney } from '@orbe/utils';
import { useRouter } from 'next/navigation';
import { useEffect, useState } from 'react';
import { getStoredConsoleToken } from '../ConsoleProviders';
import { ConsoleShell } from '../ConsoleShell';
import { ConsoleAuthBanner } from '@/features/console/ConsoleAuthBanner';
import { TenantDetailDialog } from '@/features/console/TenantDetailDialog';
import { TENANT_STATUS_INFO } from '@/features/console/metrics';

const STATUS_FILTERS: { code: string; label: string }[] = [
  { code: '', label: 'Todos' },
  { code: 'Trial', label: 'Em trial' },
  { code: 'Active', label: 'Ativos' },
  { code: 'PastDue', label: 'Pagamento pendente' },
  { code: 'ReadOnly', label: 'Somente leitura' },
  { code: 'Suspended', label: 'Suspensos' },
  { code: 'Canceled', label: 'Cancelados' },
];

export default function ConsoleTenantsPage() {
  const router = useRouter();
  const [hasToken, setHasToken] = useState(false);
  const [search, setSearch] = useState('');
  const [statusFilter, setStatusFilter] = useState('');
  const [page, setPage] = useState(0);
  const [pageSize, setPageSize] = useState(25);
  const [selectedTenant, setSelectedTenant] = useState<ConsoleTenantDto | null>(null);
  const [toast, setToast] = useState<string | null>(null);

  useEffect(() => {
    if (getStoredConsoleToken()) {
      setHasToken(true);
      return;
    }
    fetch('/api/auth/session')
      .then((r) => r.json())
      .then((d: { authenticated?: boolean }) => setHasToken(Boolean(d.authenticated)))
      .catch(() => setHasToken(false));
  }, []);

  const catalog = okData(useGetPlatformCatalog().data);
  const plans = catalog?.plans ?? [];
  const profiles = catalog?.profiles ?? [];

  const tenantsQuery = useConsoleSearchTenants({
    q: search || undefined,
    status: statusFilter || undefined,
    page: page + 1,
    pageSize,
  });

  const tenantsPage = okData(tenantsQuery.data);
  const tenants = tenantsPage?.items ?? [];
  const authError =
    tenantsQuery.error instanceof ApiError && (tenantsQuery.error.status === 401 || tenantsQuery.error.status === 403);

  return (
    <ConsoleShell
      hasToken={hasToken && !authError}
      onLogout={() => {
        setHasToken(false);
        tenantsQuery.refetch();
      }}
    >
      <PageContainer>
        <PageHeader
          title="Tenants"
          subtitle={tenantsPage ? `${tenantsPage.totalCount} conta(s) encontrada(s)` : 'Contas contratantes da plataforma'}
          onBack={() => router.push('/')}
        />

        {(!hasToken || authError) && (
          <ConsoleAuthBanner
            onAuthenticated={() => {
              setHasToken(true);
              tenantsQuery.refetch();
            }}
          />
        )}

        <Stack spacing={2} sx={{ mb: 2 }}>
          <SearchField
            value={search}
            onChange={(v) => {
              setSearch(v);
              setPage(0);
            }}
            placeholder="Buscar por nome do negócio ou subdomínio…"
          />
          <Stack direction="row" spacing={1} sx={{ flexWrap: 'wrap', gap: 1 }}>
            {STATUS_FILTERS.map((f) => (
              <Chip
                key={f.code || 'all'}
                label={f.label}
                color={statusFilter === f.code ? 'primary' : 'default'}
                variant={statusFilter === f.code ? 'filled' : 'outlined'}
                onClick={() => {
                  setStatusFilter(f.code);
                  setPage(0);
                }}
              />
            ))}
          </Stack>
        </Stack>

        {authError ? (
          <EmptyState
            title="Autenticação necessária"
            description="Conecte-se com um token de administrador da plataforma (scope=platform) para consultar e gerenciar os tenants."
          />
        ) : (
          <ResponsiveList
            rows={tenants}
            getRowId={(t) => t.id}
            loading={tenantsQuery.isLoading}
            error={tenantsQuery.isError && !authError}
            onRetry={() => tenantsQuery.refetch()}
            onRowClick={(t) => setSelectedTenant(t)}
            rowCount={tenantsPage?.totalCount ?? 0}
            pagination={{ page, pageSize }}
            onPaginationChange={(model) => {
              setPage(model.page);
              setPageSize(model.pageSize);
            }}
            empty={
              <EmptyState
                title="Nenhum tenant encontrado"
                description={search || statusFilter ? 'Tente limpar os filtros de busca.' : 'Ainda não há contas cadastradas.'}
                action={
                  (search || statusFilter) && (
                    <Button
                      variant="outlined"
                      onClick={() => {
                        setSearch('');
                        setStatusFilter('');
                      }}
                    >
                      Limpar filtros
                    </Button>
                  )
                }
              />
            }
            columns={[
              { field: 'name', headerName: 'Negócio', flex: 2, mobile: 'title' },
              {
                field: 'slug',
                headerName: 'Subdomínio',
                flex: 1.5,
                mobile: 'subtitle',
                render: (t) => `${t.slug}.orbe.app`,
              },
              {
                field: 'profileCode',
                headerName: 'Perfil',
                flex: 1.5,
                mobile: 'meta',
                render: (t) => profiles.find((p) => p.code === t.profileCode)?.name ?? t.profileCode,
              },
              {
                field: 'planCode',
                headerName: 'Plano',
                flex: 1.3,
                mobile: 'meta',
                render: (t) => {
                  const plan = plans.find((p) => p.code === t.planCode);
                  return plan ? `${plan.name} (${formatMoney(plan.monthlyPrice)})` : t.planCode;
                },
              },
              {
                field: 'modules',
                headerName: 'Módulos',
                flex: 0.8,
                mobile: 'hidden',
                render: (t) => `${t.modules} ativo(s)`,
              },
              {
                field: 'trialEndsAt',
                headerName: 'Fim do trial',
                flex: 1,
                mobile: 'hidden',
                render: (t) => (t.trialEndsAt ? formatDate(t.trialEndsAt) : '—'),
              },
              {
                field: 'createdAt',
                headerName: 'Cadastro',
                flex: 1,
                mobile: 'hidden',
                render: (t) => formatDate(t.createdAt),
              },
              {
                field: 'status',
                headerName: 'Situação',
                flex: 1.2,
                mobile: 'trailing',
                render: (t) => {
                  const s = TENANT_STATUS_INFO[t.status] ?? { label: t.status, tone: 'neutral' as const };
                  return <StatusChip label={s.label} tone={s.tone} />;
                },
              },
            ]}
          />
        )}

        <TenantDetailDialog
          tenant={selectedTenant}
          plans={plans}
          profiles={profiles}
          onClose={() => setSelectedTenant(null)}
          onUpdated={(msg) => setToast(msg)}
        />
        <Snackbar open={Boolean(toast)} autoHideDuration={4000} onClose={() => setToast(null)} message={toast} />
      </PageContainer>
    </ConsoleShell>
  );
}
