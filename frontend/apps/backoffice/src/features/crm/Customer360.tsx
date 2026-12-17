'use client';

import AddIcon from '@mui/icons-material/Add';
import Alert from '@mui/material/Alert';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import LinearProgress from '@mui/material/LinearProgress';
import Paper from '@mui/material/Paper';
import Stack from '@mui/material/Stack';
import Typography from '@mui/material/Typography';
import { okData, sendSurvey, useGetCustomer360 } from '@mawi/api-client';
import { StatCard, StatusChip } from '@mawi/ui';
import { formatDate, formatMoney, formatTime } from '@mawi/utils';
import { useTranslations } from 'next-intl';
import { useState } from 'react';
import { apiMessage } from '@/features/storefront/store';
import { CLASS_TONE, whatsappLink } from './crm';
import { Ledger } from './CrmMarketing';
import { ActivityDialog, ActivityLine } from './CrmScreens';

/** Ficha 360 (F11-FE-01, RN-CRM-01): indicadores com RFM, fidelidade, negócios, atividades e linha do tempo unificada. */
export function Customer360({ customerId }: { customerId: string }) {
  const t = useTranslations('crm');
  const query = useGetCustomer360(customerId);
  const view = okData(query.data);
  const [adding, setAdding] = useState(false);
  const [info, setInfo] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);
  if (!view) return <LinearProgress />;
  const ind = view.indicators;
  const wa = whatsappLink(view.phone);
  const nps = async () => {
    try {
      await sendSurvey({ customerId });
      setInfo(t('npsSent'));
    } catch (e) {
      setError(apiMessage(e, t('error')));
    }
  };
  return (
    <Stack spacing={2}>
      {info && (
        <Alert severity="success" onClose={() => setInfo(null)}>
          {info}
        </Alert>
      )}
      {error && (
        <Alert severity="error" onClose={() => setError(null)}>
          {error}
        </Alert>
      )}
      <Stack direction="row" spacing={1} useFlexGap sx={{ flexWrap: 'wrap', alignItems: 'center' }}>
        {ind.class && <StatusChip label={t(`class_${ind.class as 'New'}`)} tone={CLASS_TONE[ind.class] ?? 'neutral'} />}
        {view.lastNps != null && <StatusChip label={`${t('lastNps')}: ${view.lastNps}`} tone={view.lastNps >= 9 ? 'success' : view.lastNps >= 7 ? 'neutral' : 'danger'} />}
        <Box sx={{ flex: 1 }} />
        {wa && (
          <Button href={wa} target="_blank" rel="noreferrer">
            {t('whatsapp')}
          </Button>
        )}
        <Button onClick={() => void nps()}>{t('sendNps')}</Button>
        <Button startIcon={<AddIcon />} onClick={() => setAdding(true)}>
          {t('newActivity')}
        </Button>
      </Stack>
      {ind.orders === 0 ? (
        <Typography color="text.secondary">{t('noPurchases')}</Typography>
      ) : (
        <Box sx={{ display: 'grid', gap: 1.5, gridTemplateColumns: { xs: '1fr 1fr', md: 'repeat(4, 1fr)' } }}>
          <StatCard label={t('orders')} value={String(ind.orders)} hint={ind.avgIntervalDays > 0 ? t('avgInterval', { days: Math.round(ind.avgIntervalDays) }) : undefined} />
          <StatCard label={t('totalSpent')} value={formatMoney(ind.total)} />
          <StatCard label={t('avgTicket')} value={formatMoney(ind.avgTicket)} />
          <StatCard label={t('lastPurchase')} value={ind.lastAt ? formatDate(ind.lastAt) : '—'} hint={ind.daysSinceLast != null ? t('daysAgo', { days: ind.daysSinceLast }) : undefined} />
        </Box>
      )}
      {view.loyalty && (
        <Paper variant="outlined" sx={{ p: 2 }}>
          <Typography variant="subtitle1" fontWeight={700} gutterBottom>
            {t('tabLoyalty')}
          </Typography>
          <Ledger t={t} customerId={customerId} />
        </Paper>
      )}
      {(view.openDeals.length > 0 || view.openActivities.length > 0) && (
        <Paper variant="outlined" sx={{ p: 2 }}>
          {view.openDeals.length > 0 && <Typography variant="subtitle2">{t('openDeals')}</Typography>}
          {view.openDeals.map((d) => (
            <Typography key={d.id} variant="body2">
              {d.title} · {d.stageName} · {formatMoney(d.value)}
            </Typography>
          ))}
          {view.openActivities.length > 0 && (
            <Typography variant="subtitle2" sx={{ mt: 1 }}>
              {t('openActivities')}
            </Typography>
          )}
          <Stack spacing={0.75}>
            {view.openActivities.map((a) => (
              <ActivityLine key={a.id} a={a} t={t} onDone={() => void query.refetch()} />
            ))}
          </Stack>
        </Paper>
      )}
      <Paper variant="outlined" sx={{ p: 2 }}>
        <Typography variant="subtitle1" fontWeight={700} gutterBottom>
          {t('timeline')}
        </Typography>
        <Stack spacing={0.75}>
          {view.timeline.map((e, i) => (
            <Stack key={`${e.kind}-${e.refId}-${i}`} direction="row" spacing={1.5} sx={{ alignItems: 'baseline' }}>
              <Typography variant="body2" color="text.secondary" sx={{ width: 96, flexShrink: 0 }}>
                {formatDate(e.at).slice(0, 5)} {formatTime(e.at)}
              </Typography>
              <Typography variant="body2" sx={{ width: 120, flexShrink: 0 }} fontWeight={600}>
                {t(`kind_${e.kind as 'Purchase'}`)}
              </Typography>
              <Typography variant="body2" sx={{ flex: 1 }}>
                {e.title}
                {e.detail ? ` · ${e.detail}` : ''}
              </Typography>
              {e.amount != null && <Typography variant="body2">{e.kind === 'Loyalty' ? e.amount : formatMoney(e.amount)}</Typography>}
            </Stack>
          ))}
        </Stack>
      </Paper>
      {adding && <ActivityDialog t={t} customerId={customerId} onClose={() => setAdding(false)} onDone={() => { setAdding(false); void query.refetch(); }} />}
    </Stack>
  );
}
