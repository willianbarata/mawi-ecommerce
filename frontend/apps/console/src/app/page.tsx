'use client';

import Alert from '@mui/material/Alert';
import Button from '@mui/material/Button';
import Card from '@mui/material/Card';
import CardActionArea from '@mui/material/CardActionArea';
import CardContent from '@mui/material/CardContent';
import Grid from '@mui/material/Grid';
import Snackbar from '@mui/material/Snackbar';
import Stack from '@mui/material/Stack';
import Typography from '@mui/material/Typography';
import AccountTreeOutlinedIcon from '@mui/icons-material/AccountTreeOutlined';
import ApartmentOutlinedIcon from '@mui/icons-material/ApartmentOutlined';
import AutorenewIcon from '@mui/icons-material/Autorenew';
import HourglassEmptyIcon from '@mui/icons-material/HourglassEmpty';
import PaymentsOutlinedIcon from '@mui/icons-material/PaymentsOutlined';
import TrendingDownIcon from '@mui/icons-material/TrendingDown';
import WarningAmberOutlinedIcon from '@mui/icons-material/WarningAmberOutlined';
import WorkspacePremiumOutlinedIcon from '@mui/icons-material/WorkspacePremiumOutlined';
import {
  ApiError,
  consoleRunDunning,
  getConsoleSearchTenantsQueryKey,
  okData,
  useConsoleSearchTenants,
  useGetPlatformCatalog,
  type ConsoleTenantDto,
} from '@mawi/api-client';
import { EmptyState, LoadingSkeleton, PageContainer, PageHeader, ResponsiveList, StatCard, StatusChip } from '@mawi/ui';
import { formatDate, formatMoney } from '@mawi/utils';
import { useQueryClient } from '@tanstack/react-query';
import NextLink from 'next/link';
import { useEffect, useState } from 'react';
import { getStoredConsoleToken } from './ConsoleProviders';
import { ConsoleShell } from './ConsoleShell';
import { ConsoleAuthBanner } from '@/features/console/ConsoleAuthBanner';
import { TenantDetailDialog } from '@/features/console/TenantDetailDialog';
import { computeConsoleMetrics, TENANT_STATUS_INFO } from '@/features/console/metrics';

/**
 * Console do super admin (docs/20 §20.1 — F1-FE-09):
 * Métricas (MRR, tenants ativos, em trial, churn), régua de inadimplência, tenants recentes e atalhos para planos e perfis.
 */
export default function ConsoleHome() {
  const queryClient = useQueryClient();
  const [hasToken, setHasToken] = useState(false);
  const [selectedTenant, setSelectedTenant] = useState<ConsoleTenantDto | null>(null);
  const [runningDunning, setRunningDunning] = useState(false);
  const [toast, setToast] = useState<string | null>(null);

  useEffect(() => {
    const localToken = Boolean(getStoredConsoleToken());
    if (localToken) {
      setHasToken(true);
      return;
    }
    fetch('/api/auth/session')
      .then((r) => r.json())
      .then((d: { authenticated?: boolean }) => setHasToken(Boolean(d.authenticated)))
      .catch(() => setHasToken(false));
  }, []);

  const catalogQuery = useGetPlatformCatalog();
  const tenantsQuery = useConsoleSearchTenants({ page: 1, pageSize: 100 });

  const catalog = okData(catalogQuery.data);
  const tenantsPage = okData(tenantsQuery.data);
  const plans = catalog?.plans ?? [];
  const profiles = catalog?.profiles ?? [];
  const tenants = tenantsPage?.items ?? [];
  const metrics = computeConsoleMetrics(tenants, plans, tenantsPage?.totalCount);

  const authError =
    tenantsQuery.error instanceof ApiError && (tenantsQuery.error.status === 401 || tenantsQuery.error.status === 403);

  const handleRunDunning = async () => {
    setRunningDunning(true);
    try {
      const result = okData(await consoleRunDunning()) ?? 0;
      await queryClient.invalidateQueries({ queryKey: getConsoleSearchTenantsQueryKey() });
      setToast(result > 0 ? `Régua aplicada: ${result} conta(s) atualizada(s).` : 'Régua executada: nenhuma conta mudou de faixa.');
    } catch (e) {
      setToast(e instanceof ApiError ? e.message : 'Não foi possível executar a régua de inadimplência.');
    } finally {
      setRunningDunning(false);
    }
  };

  return (
    <ConsoleShell
      hasToken={hasToken && !authError}
      onLogout={() => {
        setHasToken(false);
        queryClient.invalidateQueries({ queryKey: getConsoleSearchTenantsQueryKey() });
      }}
    >
      <PageContainer>
        <PageHeader
          title="Console da plataforma"
          subtitle="Supervisão SaaS: métricas financeiras, contas contratantes, planos e perfis"
          actions={
            <Button
              variant="outlined"
              startIcon={<AutorenewIcon />}
              disabled={runningDunning || authError}
              onClick={handleRunDunning}
            >
              {runningDunning ? 'Aplicando régua…' : 'Rodar régua de inadimplência'}
            </Button>
          }
        />

        {(!hasToken || authError) && (
          <ConsoleAuthBanner
            onAuthenticated={() => {
              setHasToken(true);
              tenantsQuery.refetch();
            }}
          />
        )}

        <Grid container spacing={2} sx={{ mb: 3 }}>
          <Grid size={{ xs: 12, sm: 6, md: 3 }}>
            <StatCard
              label="MRR"
              value={formatMoney(metrics.mrr)}
              icon={<PaymentsOutlinedIcon fontSize="small" />}
              hint={`${metrics.activeCount + metrics.pastDueCount} assinatura(s) pagante(s)`}
            />
          </Grid>
          <Grid size={{ xs: 12, sm: 6, md: 3 }}>
            <StatCard
              label="Tenants ativos"
              value={String(metrics.activeCount)}
              icon={<ApartmentOutlinedIcon fontSize="small" />}
              hint={`Total cadastrado: ${metrics.totalCount}`}
            />
          </Grid>
          <Grid size={{ xs: 12, sm: 6, md: 3 }}>
            <StatCard
              label="Em trial"
              value={String(metrics.trialCount)}
              icon={<HourglassEmptyIcon fontSize="small" />}
              hint="Período de teste (14 dias)"
            />
          </Grid>
          <Grid size={{ xs: 12, sm: 6, md: 3 }}>
            <StatCard
              label="Churn (30 dias)"
              value={`${metrics.churnRatePercent}%`}
              icon={<TrendingDownIcon fontSize="small" />}
              hint={`${metrics.canceledCount} cancelado(s)`}
            />
          </Grid>
        </Grid>

        {(metrics.pastDueCount > 0 || metrics.readOnlyCount > 0 || metrics.suspendedCount > 0) && (
          <Alert severity="warning" icon={<WarningAmberOutlinedIcon />} sx={{ mb: 3 }}>
            Atenção à régua de inadimplência (RN-PLT-02):{' '}
            <strong>{metrics.pastDueCount}</strong> com pagamento pendente,{' '}
            <strong>{metrics.readOnlyCount}</strong> em modo somente leitura (+10 dias) e{' '}
            <strong>{metrics.suspendedCount}</strong> suspenso(s) (+30 dias).
          </Alert>
        )}

        <Grid container spacing={2} sx={{ mb: 3 }}>
          <Grid size={{ xs: 12, sm: 4 }}>
            <Card sx={{ height: '100%' }}>
              <CardActionArea component={NextLink} href="/tenants" sx={{ height: '100%' }}>
                <CardContent>
                  <Stack direction="row" spacing={1.5} sx={{ alignItems: 'center', mb: 1, color: 'primary.main' }}>
                    <ApartmentOutlinedIcon />
                    <Typography variant="subtitle1" color="text.primary">
                      Tenants ({metrics.totalCount})
                    </Typography>
                  </Stack>
                  <Typography variant="body2" color="text.secondary">
                    Pesquisar contas, filtrar por status, consultar plano, perfil e alterar situação.
                  </Typography>
                </CardContent>
              </CardActionArea>
            </Card>
          </Grid>
          <Grid size={{ xs: 12, sm: 4 }}>
            <Card sx={{ height: '100%' }}>
              <CardActionArea component={NextLink} href="/planos" sx={{ height: '100%' }}>
                <CardContent>
                  <Stack direction="row" spacing={1.5} sx={{ alignItems: 'center', mb: 1, color: 'primary.main' }}>
                    <WorkspacePremiumOutlinedIcon />
                    <Typography variant="subtitle1" color="text.primary">
                      Planos ({plans.length})
                    </Typography>
                  </Stack>
                  <Typography variant="body2" color="text.secondary">
                    Preços mensais, limites de módulos comerciais, usuários, unidades e distribuição de contas.
                  </Typography>
                </CardContent>
              </CardActionArea>
            </Card>
          </Grid>
          <Grid size={{ xs: 12, sm: 4 }}>
            <Card sx={{ height: '100%' }}>
              <CardActionArea component={NextLink} href="/perfis" sx={{ height: '100%' }}>
                <CardContent>
                  <Stack direction="row" spacing={1.5} sx={{ alignItems: 'center', mb: 1, color: 'primary.main' }}>
                    <AccountTreeOutlinedIcon />
                    <Typography variant="subtitle1" color="text.primary">
                      Perfis de negócio ({profiles.length})
                    </Typography>
                  </Stack>
                  <Typography variant="body2" color="text.secondary">
                    Presets por segmento, módulos habilitados por padrão, terminologia e busca entre os ~200 segmentos.
                  </Typography>
                </CardContent>
              </CardActionArea>
            </Card>
          </Grid>
        </Grid>

        <Stack direction="row" sx={{ justifyContent: 'space-between', alignItems: 'center', mb: 1.5 }}>
          <Typography variant="h6">Contas recentes</Typography>
          <Button component={NextLink} href="/tenants" size="small">
            Ver todos os tenants
          </Button>
        </Stack>

        {tenantsQuery.isLoading ? (
          <LoadingSkeleton variant="cards" rows={4} />
        ) : authError ? (
          <EmptyState
            title="Conecte-se com um token da plataforma"
            description="Informe acima um token com escopo scope=platform para listar os tenants e operar a régua de cobrança. Os catálogos de Planos e Perfis já estão disponíveis no menu."
            action={
              <Stack direction="row" spacing={1}>
                <Button component={NextLink} href="/planos" variant="outlined">
                  Ver planos
                </Button>
                <Button component={NextLink} href="/perfis" variant="outlined">
                  Ver perfis
                </Button>
              </Stack>
            }
          />
        ) : (
          <ResponsiveList
            rows={tenants.slice(0, 10)}
            getRowId={(t) => t.id}
            loading={tenantsQuery.isLoading}
            error={tenantsQuery.isError && !authError}
            onRetry={() => tenantsQuery.refetch()}
            onRowClick={(t) => setSelectedTenant(t)}
            empty={<EmptyState title="Nenhum tenant cadastrado" description="Novas contas criadas pelo onboarding aparecerão aqui." />}
            columns={[
              { field: 'name', headerName: 'Negócio', flex: 2, mobile: 'title' },
              {
                field: 'slug',
                headerName: 'Subdomínio',
                flex: 1.5,
                mobile: 'subtitle',
                render: (t) => `${t.slug}.mawi.app`,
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
                flex: 1,
                mobile: 'meta',
                render: (t) => plans.find((p) => p.code === t.planCode)?.name ?? t.planCode,
              },
              {
                field: 'createdAt',
                headerName: 'Criado em',
                flex: 1,
                mobile: 'hidden',
                render: (t) => formatDate(t.createdAt),
              },
              {
                field: 'status',
                headerName: 'Status',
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
