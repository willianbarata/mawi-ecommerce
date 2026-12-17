'use client';

import Alert from '@mui/material/Alert';
import Card from '@mui/material/Card';
import CardContent from '@mui/material/CardContent';
import Grid from '@mui/material/Grid';
import Stack from '@mui/material/Stack';
import Switch from '@mui/material/Switch';
import Typography from '@mui/material/Typography';
import {
  ApiError,
  disableModule,
  enableModule,
  getGetCurrentTenantQueryKey,
  getGetMeContextQueryKey,
  okData,
  useGetCurrentTenant,
  useGetPlatformCatalog,
} from '@mawi/api-client';
import { LoadingSkeleton, PageContainer, PageHeader, StatusChip } from '@mawi/ui';
import { formatDate, formatMoney } from '@mawi/utils';
import { useQueryClient } from '@tanstack/react-query';
import { useRouter } from 'next/navigation';
import { useState } from 'react';

const MODULES: Record<string, { name: string; description: string }> = {
  foodservice: { name: 'Cardápio digital e restaurante', description: 'Cardápio online, delivery, mesas, garçom e cozinha.' },
  ecommerce: { name: 'Loja virtual', description: 'Vitrine, carrinho, frete e checkout com Pix.' },
  scheduling: { name: 'Agendamento', description: 'Agenda online, lembretes, pacotes e comissões.' },
  pos: { name: 'PDV', description: 'Frente de caixa com NFC-e, funciona sem internet.' },
  serviceorders: { name: 'Ordem de serviço', description: 'Orçamento, aprovação pelo WhatsApp e garantia.' },
  crm: { name: 'CRM', description: 'Funil, campanhas, cashback e NPS.' },
};

/** Loja de módulos (docs/20 §20.1): ligar/desligar respeitando o plano; desligar preserva dados. */
export default function ModulosPage() {
  const router = useRouter();
  const queryClient = useQueryClient();
  const tenant = okData(useGetCurrentTenant().data);
  const catalog = okData(useGetPlatformCatalog().data);
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState<string | null>(null);
  const plan = catalog?.plans.find((p) => p.code === tenant?.planCode);

  const toggle = async (code: string, enabled: boolean) => {
    setBusy(code);
    setError(null);
    try {
      if (enabled) await enableModule(code);
      else await disableModule(code);
      await Promise.all([
        queryClient.invalidateQueries({ queryKey: getGetCurrentTenantQueryKey() }),
        queryClient.invalidateQueries({ queryKey: getGetMeContextQueryKey() }),
      ]);
    } catch (e) {
      setError(e instanceof ApiError ? e.message : 'Não foi possível alterar o módulo.');
    } finally {
      setBusy(null);
    }
  };

  if (!tenant || !catalog) return <PageContainer><LoadingSkeleton variant="cards" /></PageContainer>;

  return (
    <PageContainer>
      <PageHeader title="Módulos e assinatura" onBack={() => router.push('/configuracoes')} />
      <Card sx={{ mb: 2 }}>
        <CardContent>
          <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1} sx={{ justifyContent: 'space-between' }}>
            <div>
              <Typography variant="subtitle1">Plano {plan?.name ?? tenant.planCode}</Typography>
              <Typography variant="body2" color="text.secondary">
                {plan ? `${formatMoney(plan.monthlyPrice)}/mês · até ${plan.maxCommercialModules} módulos · ${plan.maxUsers} usuários` : ''}
              </Typography>
            </div>
            {tenant.status === 'Trial' && tenant.trialEndsAt && <StatusChip label={`Teste grátis até ${formatDate(tenant.trialEndsAt)}`} tone="info" />}
          </Stack>
        </CardContent>
      </Card>
      {error && <Alert severity="warning" sx={{ mb: 2 }}>{error}</Alert>}
      <Grid container spacing={2}>
        {catalog.commercialModules.map((code) => {
          const enabled = tenant.enabledModules.includes(code);
          const info = MODULES[code] ?? { name: code, description: '' };
          return (
            <Grid key={code} size={{ xs: 12, sm: 6 }}>
              <Card sx={{ height: '100%' }}>
                <CardContent>
                  <Stack direction="row" spacing={1} sx={{ alignItems: 'flex-start' }}>
                    <div style={{ flex: 1 }}>
                      <Typography variant="subtitle1">{info.name}</Typography>
                      <Typography variant="body2" color="text.secondary">{info.description}</Typography>
                    </div>
                    <Switch checked={enabled} disabled={busy === code} onChange={(e) => toggle(code, e.target.checked)} slotProps={{ input: { 'aria-label': info.name } }} />
                  </Stack>
                </CardContent>
              </Card>
            </Grid>
          );
        })}
      </Grid>
      <Typography variant="caption" color="text.secondary" sx={{ display: 'block', mt: 2 }}>
        Desligar um módulo apenas oculta as telas: seus dados ficam guardados.
      </Typography>
    </PageContainer>
  );
}
