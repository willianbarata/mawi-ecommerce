'use client';

import Alert from '@mui/material/Alert';
import Button from '@mui/material/Button';
import Card from '@mui/material/Card';
import CardContent from '@mui/material/CardContent';
import Divider from '@mui/material/Divider';
import Grid from '@mui/material/Grid';
import Stack from '@mui/material/Stack';
import Typography from '@mui/material/Typography';
import CheckCircleOutlineIcon from '@mui/icons-material/CheckCircleOutline';
import CancelOutlinedIcon from '@mui/icons-material/CancelOutlined';
import OpenInNewIcon from '@mui/icons-material/OpenInNew';
import WarningAmberOutlinedIcon from '@mui/icons-material/WarningAmberOutlined';
import {
  ApiError,
  consoleSetTenantStatus,
  getConsoleSearchTenantsQueryKey,
  type ConsoleTenantDto,
  type PlanDto,
  type ProfileDto,
} from '@orbe/api-client';
import { ResponsiveDialog, StatusChip } from '@orbe/ui';
import { formatDate, formatDateTime, formatMoney } from '@orbe/utils';
import { useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { MODULE_NAMES, TENANT_STATUS_INFO } from './metrics';

export interface TenantDetailDialogProps {
  tenant: ConsoleTenantDto | null;
  plans: PlanDto[];
  profiles: ProfileDto[];
  onClose: () => void;
  onUpdated?: (message: string) => void;
}

export function TenantDetailDialog({ tenant, plans, profiles, onClose, onUpdated }: TenantDetailDialogProps) {
  const queryClient = useQueryClient();
  const [busyAction, setBusyAction] = useState<string | null>(null);
  const [confirmCancel, setConfirmCancel] = useState(false);
  const [error, setError] = useState<string | null>(null);

  if (!tenant) return null;

  const plan = plans.find((p) => p.code === tenant.planCode);
  const profile = profiles.find((p) => p.code === tenant.profileCode);
  const statusInfo = TENANT_STATUS_INFO[tenant.status] ?? {
    label: tenant.status,
    tone: 'neutral' as const,
    description: '',
  };

  const runStatusAction = async (action: 'activate' | 'past-due' | 'cancel', successMessage: string) => {
    setBusyAction(action);
    setError(null);
    try {
      await consoleSetTenantStatus(tenant.id, action);
      await queryClient.invalidateQueries({ queryKey: getConsoleSearchTenantsQueryKey() });
      setConfirmCancel(false);
      onUpdated?.(successMessage);
      onClose();
    } catch (e) {
      setError(e instanceof ApiError ? e.message : 'Não foi possível alterar o status do tenant.');
    } finally {
      setBusyAction(null);
    }
  };

  return (
    <ResponsiveDialog
      open
      title={tenant.name}
      onClose={onClose}
      actions={
        <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1} sx={{ width: '100%', justifyContent: 'space-between' }}>
          <Stack direction="row" spacing={1} sx={{ flexWrap: 'wrap' }}>
            {tenant.status !== 'Active' && (
              <Button
                variant="contained"
                color="success"
                startIcon={<CheckCircleOutlineIcon />}
                disabled={busyAction !== null}
                onClick={() => runStatusAction('activate', `Conta "${tenant.name}" ativada com sucesso.`)}
              >
                Ativar conta
              </Button>
            )}
            {tenant.status !== 'PastDue' && tenant.status !== 'Canceled' && (
              <Button
                variant="outlined"
                color="warning"
                startIcon={<WarningAmberOutlinedIcon />}
                disabled={busyAction !== null}
                onClick={() => runStatusAction('past-due', `Conta "${tenant.name}" marcada com pagamento pendente.`)}
              >
                Marcar inadimplente
              </Button>
            )}
            {tenant.status !== 'Canceled' && !confirmCancel && (
              <Button
                variant="outlined"
                color="error"
                startIcon={<CancelOutlinedIcon />}
                disabled={busyAction !== null}
                onClick={() => setConfirmCancel(true)}
              >
                Cancelar assinatura
              </Button>
            )}
            {confirmCancel && (
              <Button
                variant="contained"
                color="error"
                disabled={busyAction !== null}
                onClick={() => runStatusAction('cancel', `Assinatura de "${tenant.name}" cancelada.`)}
              >
                Confirmar cancelamento
              </Button>
            )}
          </Stack>
          <Button onClick={onClose}>Fechar</Button>
        </Stack>
      }
    >
      <Stack spacing={2.5} sx={{ pt: 1 }}>
        {error && <Alert severity="error">{error}</Alert>}
        {confirmCancel && (
          <Alert severity="warning" onClose={() => setConfirmCancel(false)}>
            Confirma o cancelamento desta conta? Os dados permanecem guardados por 90 dias para exportação (RN-PLT-02), mas o acesso é encerrado imediatamente.
          </Alert>
        )}

        <Card variant="outlined">
          <CardContent>
            <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1.5} sx={{ justifyContent: 'space-between', alignItems: { sm: 'center' } }}>
              <div>
                <Typography variant="overline" color="text.secondary">
                  Situação da assinatura
                </Typography>
                <Stack direction="row" spacing={1} sx={{ alignItems: 'center', mt: 0.5 }}>
                  <StatusChip label={statusInfo.label} tone={statusInfo.tone} />
                  <Typography variant="body2" color="text.secondary">
                    {tenant.slug}.orbe.app
                  </Typography>
                </Stack>
              </div>
              <Button
                size="small"
                variant="outlined"
                endIcon={<OpenInNewIcon fontSize="small" />}
                href={`https://${tenant.slug}.orbe.app`}
                target="_blank"
                rel="noopener noreferrer"
              >
                Abrir vitrine
              </Button>
            </Stack>
            {statusInfo.description && (
              <Typography variant="body2" color="text.secondary" sx={{ mt: 1.5 }}>
                {statusInfo.description}
              </Typography>
            )}
          </CardContent>
        </Card>

        <Grid container spacing={2}>
          <Grid size={{ xs: 12, sm: 6 }}>
            <Card variant="outlined" sx={{ height: '100%' }}>
              <CardContent>
                <Typography variant="overline" color="text.secondary">
                  Plano contratado
                </Typography>
                <Typography variant="h6" sx={{ mt: 0.5 }}>
                  {plan?.name ?? tenant.planCode}
                </Typography>
                <Typography variant="body2" color="text.secondary">
                  {plan ? `${formatMoney(plan.monthlyPrice)}/mês` : 'Valor sob consulta'}
                </Typography>
                <Divider sx={{ my: 1.5 }} />
                <Stack spacing={0.5}>
                  <Typography variant="body2">
                    Módulos comerciais ativos: <strong>{tenant.modules}</strong>
                    {plan ? ` de ${plan.maxCommercialModules}` : ''}
                  </Typography>
                  {plan && (
                    <>
                      <Typography variant="body2">
                        Limite de usuários: <strong>{plan.maxUsers}</strong>
                      </Typography>
                      <Typography variant="body2">
                        Unidades incluídas: <strong>{plan.maxEstablishments}</strong>
                      </Typography>
                    </>
                  )}
                </Stack>
              </CardContent>
            </Card>
          </Grid>

          <Grid size={{ xs: 12, sm: 6 }}>
            <Card variant="outlined" sx={{ height: '100%' }}>
              <CardContent>
                <Typography variant="overline" color="text.secondary">
                  Perfil de negócio
                </Typography>
                <Typography variant="h6" sx={{ mt: 0.5 }}>
                  {profile?.name ?? tenant.profileCode}
                </Typography>
                <Typography variant="body2" color="text.secondary">
                  {profile?.description ?? 'Perfil personalizado'}
                </Typography>
                {profile && profile.defaultModules.length > 0 && (
                  <>
                    <Divider sx={{ my: 1.5 }} />
                    <Typography variant="caption" color="text.secondary" sx={{ display: 'block', mb: 0.5 }}>
                      Módulos padrão do perfil:
                    </Typography>
                    <Stack direction="row" spacing={0.5} sx={{ flexWrap: 'wrap', gap: 0.5 }}>
                      {profile.defaultModules.map((mod) => (
                        <StatusChip key={mod} label={MODULE_NAMES[mod] ?? mod} tone="info" />
                      ))}
                    </Stack>
                  </>
                )}
              </CardContent>
            </Card>
          </Grid>
        </Grid>

        <Card variant="outlined">
          <CardContent>
            <Typography variant="overline" color="text.secondary">
              Datas e identificadores
            </Typography>
            <Grid container spacing={2} sx={{ mt: 0.5 }}>
              <Grid size={{ xs: 12, sm: 4 }}>
                <Typography variant="caption" color="text.secondary">
                  ID do Tenant
                </Typography>
                <Typography variant="body2" sx={{ fontFamily: 'monospace', wordBreak: 'break-all' }}>
                  {tenant.id}
                </Typography>
              </Grid>
              <Grid size={{ xs: 6, sm: 4 }}>
                <Typography variant="caption" color="text.secondary">
                  Criado em
                </Typography>
                <Typography variant="body2">{formatDateTime(tenant.createdAt)}</Typography>
              </Grid>
              <Grid size={{ xs: 6, sm: 4 }}>
                <Typography variant="caption" color="text.secondary">
                  Fim do período de teste
                </Typography>
                <Typography variant="body2">{tenant.trialEndsAt ? formatDate(tenant.trialEndsAt) : '—'}</Typography>
              </Grid>
            </Grid>
          </CardContent>
        </Card>
      </Stack>
    </ResponsiveDialog>
  );
}
