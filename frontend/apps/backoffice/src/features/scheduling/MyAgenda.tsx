'use client';

import ChevronLeftIcon from '@mui/icons-material/ChevronLeft';
import ChevronRightIcon from '@mui/icons-material/ChevronRight';
import Alert from '@mui/material/Alert';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import IconButton from '@mui/material/IconButton';
import Paper from '@mui/material/Paper';
import Stack from '@mui/material/Stack';
import Typography from '@mui/material/Typography';
import { changeMyAppointmentStatus, okData, useGetMyCalendar, useGetMyCommissions, useGetMyProfessional, type AppointmentDto } from '@mawi/api-client';
import { DateField, EmptyState, LoadingSkeleton, StatusChip } from '@mawi/ui';
import { formatMoney, formatTime } from '@mawi/utils';
import { useTranslations } from 'next-intl';
import { useState } from 'react';
import { apiMessage } from '@/features/storefront/store';
import { dayRange, localDate, shiftDate } from './agenda';
import { RecordsDialog } from './RecordsDialog';

const TONE: Record<string, 'neutral' | 'info' | 'warning' | 'success' | 'danger'> = {
  Pending: 'warning',
  Scheduled: 'info',
  Confirmed: 'success',
  CheckedIn: 'success',
  InService: 'info',
  Completed: 'neutral',
  NoShow: 'danger',
};

/**
 * App do profissional (F9-FE-07), mobile-first: só a própria agenda do dia, chegada/início, ficha e evolução dos
 * próprios clientes e as comissões do mês. Tudo vem das rotas /scheduling/me (o servidor recusa o que não é dele).
 */
export function MyAgenda({ canRecords }: { canRecords: boolean }) {
  const t = useTranslations('agenda');
  const me = useGetMyProfessional();
  const [date, setDate] = useState(localDate(new Date()));
  const range = dayRange(date);
  const calendar = useGetMyCalendar({ from: range.from, to: range.to }, { query: { enabled: me.isSuccess, refetchInterval: 30000 } });
  const today = localDate(new Date());
  const monthStart = `${today.slice(0, 8)}01`;
  const commissions = okData(useGetMyCommissions({ from: monthStart, to: today }, { query: { enabled: me.isSuccess } }).data);
  const [open, setOpen] = useState<AppointmentDto | null>(null);
  const [error, setError] = useState<string | null>(null);

  if (me.isLoading) return <LoadingSkeleton />;
  const profile = okData(me.data);
  if (!profile) return <EmptyState title={t('notLinked')} />;

  const appointments = (okData(calendar.data) ?? []).filter((a) => a.status !== 'Canceled' && a.status !== 'Expired');
  const act = async (a: AppointmentDto, action: string) => {
    try {
      await changeMyAppointmentStatus(a.id, { action, reason: null });
      setError(null);
      void calendar.refetch();
    } catch (e) {
      setError(apiMessage(e, t('error')));
    }
  };

  return (
    <Stack spacing={2} sx={{ maxWidth: 640 }}>
      <Paper variant="outlined" sx={{ p: 2 }}>
        <Typography variant="overline" color="text.secondary">
          {t('myCommissionsMonth')}
        </Typography>
        <Typography variant="h5" fontWeight={700}>
          {formatMoney(commissions?.total ?? 0)}
        </Typography>
        <Typography variant="body2" color="text.secondary">
          {t('myCommissionsCount', { count: commissions?.entries.length ?? 0, percent: profile.commissionPercent })}
        </Typography>
      </Paper>

      <Stack direction="row" spacing={1} alignItems="center">
        <IconButton aria-label={t('previous')} onClick={() => setDate(shiftDate(date, -1))}>
          <ChevronLeftIcon />
        </IconButton>
        <Box sx={{ width: 170 }}>
          <DateField label={t('date')} value={date} onChange={setDate} size="small" />
        </Box>
        <IconButton aria-label={t('next')} onClick={() => setDate(shiftDate(date, 1))}>
          <ChevronRightIcon />
        </IconButton>
        <Button onClick={() => setDate(today)}>{t('today')}</Button>
      </Stack>
      {error && <Alert severity="error">{error}</Alert>}
      {appointments.length === 0 && <EmptyState title={t('myDayEmpty')} />}
      {appointments.map((a) => (
        <Paper key={a.id} variant="outlined" sx={{ p: 1.5 }}>
          <Stack direction="row" spacing={1.5} alignItems="center" flexWrap="wrap" useFlexGap>
            <Typography fontWeight={700} sx={{ width: 112 }} noWrap>
              {formatTime(a.startAt)}–{formatTime(a.endAt)}
            </Typography>
            <Box sx={{ flex: 1, minWidth: 160 }}>
              <Typography fontWeight={600}>{a.customerName}</Typography>
              <Typography variant="body2" color="text.secondary">
                {a.serviceName}
                {a.address ? ` · ${a.address}` : ''}
              </Typography>
            </Box>
            <StatusChip label={t(`status${a.status as 'Scheduled'}`)} tone={TONE[a.status] ?? 'neutral'} />
          </Stack>
          <Stack direction="row" spacing={1} sx={{ mt: 1 }} flexWrap="wrap" useFlexGap>
            {['Scheduled', 'Confirmed'].includes(a.status) && <Button size="small" onClick={() => void act(a, 'check-in')}>{t('checkIn')}</Button>}
            {['Scheduled', 'Confirmed', 'CheckedIn'].includes(a.status) && <Button size="small" onClick={() => void act(a, 'start')}>{t('start')}</Button>}
            {canRecords && <Button size="small" variant="outlined" onClick={() => setOpen(a)}>{t('recordsButton')}</Button>}
          </Stack>
        </Paper>
      ))}
      {open && <RecordsDialog appointment={open} canWrite mode="own" onClose={() => setOpen(null)} />}
    </Stack>
  );
}
