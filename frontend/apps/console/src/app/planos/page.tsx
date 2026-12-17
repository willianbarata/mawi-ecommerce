'use client';

import Card from '@mui/material/Card';
import CardContent from '@mui/material/CardContent';
import Chip from '@mui/material/Chip';
import Divider from '@mui/material/Divider';
import Grid from '@mui/material/Grid';
import Stack from '@mui/material/Stack';
import Typography from '@mui/material/Typography';
import CheckIcon from '@mui/icons-material/Check';
import { okData, useConsoleSearchTenants, useGetPlatformCatalog } from '@mawi/api-client';
import { ErrorState, LoadingSkeleton, PageContainer, PageHeader, StatusChip } from '@mawi/ui';
import { formatMoney } from '@mawi/utils';
import { useRouter } from 'next/navigation';
import { ConsoleShell } from '../ConsoleShell';
import { MODULE_NAMES } from '@/features/console/metrics';

export default function ConsolePlanosPage() {
  const router = useRouter();
  const catalogQuery = useGetPlatformCatalog();
  const tenantsQuery = useConsoleSearchTenants({ page: 1, pageSize: 100 });

  const catalog = okData(catalogQuery.data);
  const tenants = okData(tenantsQuery.data)?.items ?? [];
  const plans = catalog?.plans ?? [];
  const commercialModules = catalog?.commercialModules ?? [];

  return (
    <ConsoleShell>
      <PageContainer>
        <PageHeader
          title="Planos de assinatura"
          subtitle="Catálogo comercial do SaaS, limites por plano e distribuição de contas"
          onBack={() => router.push('/')}
        />

        {catalogQuery.isLoading ? (
          <LoadingSkeleton variant="cards" rows={3} />
        ) : catalogQuery.isError ? (
          <ErrorState onRetry={() => catalogQuery.refetch()} />
        ) : (
          <Stack spacing={3}>
            <Grid container spacing={2}>
              {plans.map((plan) => {
                const planTenants = tenants.filter((t) => t.planCode === plan.code);
                const activeCount = planTenants.filter((t) => t.status === 'Active' || t.status === 'PastDue').length;
                const trialCount = planTenants.filter((t) => t.status === 'Trial').length;
                const isDefaultTrial = plan.code === 'profissional';

                return (
                  <Grid key={plan.code} size={{ xs: 12, md: 4 }}>
                    <Card sx={{ height: '100%', border: isDefaultTrial ? 2 : 1, borderColor: isDefaultTrial ? 'primary.main' : 'divider' }}>
                      <CardContent>
                        <Stack spacing={1.5}>
                          <Stack direction="row" sx={{ justifyContent: 'space-between', alignItems: 'center' }}>
                            <Typography variant="h6">{plan.name}</Typography>
                            {isDefaultTrial && <StatusChip label="Padrão no Trial (14 dias)" tone="info" />}
                          </Stack>
                          <Typography variant="h4">
                            {formatMoney(plan.monthlyPrice)}
                            <Typography component="span" variant="body2" color="text.secondary">
                              /mês
                            </Typography>
                          </Typography>

                          <Divider />

                          <Stack spacing={1}>
                            <Stack direction="row" spacing={1} sx={{ alignItems: 'center' }}>
                              <CheckIcon fontSize="small" color="success" />
                              <Typography variant="body2">
                                Até <strong>{plan.maxCommercialModules}</strong> módulo(s) comercial(is) ativo(s)
                              </Typography>
                            </Stack>
                            <Stack direction="row" spacing={1} sx={{ alignItems: 'center' }}>
                              <CheckIcon fontSize="small" color="success" />
                              <Typography variant="body2">
                                Até <strong>{plan.maxUsers}</strong> usuário(s) na equipe
                              </Typography>
                            </Stack>
                            <Stack direction="row" spacing={1} sx={{ alignItems: 'center' }}>
                              <CheckIcon fontSize="small" color="success" />
                              <Typography variant="body2">
                                Até <strong>{plan.maxEstablishments}</strong> unidade(s) / CNPJ
                              </Typography>
                            </Stack>
                            <Stack direction="row" spacing={1} sx={{ alignItems: 'center' }}>
                              <CheckIcon fontSize="small" color="success" />
                              <Typography variant="body2">Núcleo completo incluído (Catálogo, Estoque, Clientes)</Typography>
                            </Stack>
                          </Stack>

                          {tenants.length > 0 && (
                            <>
                              <Divider />
                              <Stack direction="row" spacing={1} sx={{ flexWrap: 'wrap', gap: 1 }}>
                                <StatusChip label={`${activeCount} pagante(s)`} tone="success" />
                                <StatusChip label={`${trialCount} em trial`} tone="info" />
                                <Chip size="small" label={`MRR: ${formatMoney(activeCount * plan.monthlyPrice)}`} variant="outlined" />
                              </Stack>
                            </>
                          )}
                        </Stack>
                      </CardContent>
                    </Card>
                  </Grid>
                );
              })}
            </Grid>

            <Card variant="outlined">
              <CardContent>
                <Typography variant="subtitle1" gutterBottom>
                  Módulos comerciais disponíveis para contratação ({commercialModules.length})
                </Typography>
                <Typography variant="body2" color="text.secondary" sx={{ mb: 1.5 }}>
                  Todo tenant pode ligar ou desligar módulos comerciais a qualquer momento dentro do limite do seu plano. Desligar um módulo oculta as telas, mas preserva todos os dados (RN-PLT-03).
                </Typography>
                <Stack direction="row" spacing={1} sx={{ flexWrap: 'wrap', gap: 1 }}>
                  {commercialModules.map((code) => (
                    <Chip key={code} label={`${MODULE_NAMES[code] ?? code} (${code})`} variant="outlined" />
                  ))}
                </Stack>
              </CardContent>
            </Card>
          </Stack>
        )}
      </PageContainer>
    </ConsoleShell>
  );
}
