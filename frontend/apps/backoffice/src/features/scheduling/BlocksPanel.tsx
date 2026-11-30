'use client';

import DeleteOutlineIcon from '@mui/icons-material/DeleteOutline';
import Alert from '@mui/material/Alert';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import IconButton from '@mui/material/IconButton';
import MenuItem from '@mui/material/MenuItem';
import Paper from '@mui/material/Paper';
import Stack from '@mui/material/Stack';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import { createScheduleBlock, deleteScheduleBlock, okData, useListProfessionals, useListScheduleBlocks } from '@orbe/api-client';
import { DateField } from '@orbe/ui';
import { formatDate, formatTime } from '@orbe/utils';
import { useTranslations } from 'next-intl';
import { useState } from 'react';
import { apiMessage } from '@/features/storefront/store';
import { dayRange, localDate, shiftDate } from './agenda';

/** Folgas e bloqueios do profissional (F9-FE-03): somem da agenda e do agendamento online. */
export function BlocksPanel() {
  const t = useTranslations('agenda');
  const today = localDate(new Date());
  const range = { from: dayRange(today).from, to: dayRange(shiftDate(today, 60)).to };
  const query = useListScheduleBlocks(range);
  const blocks = (okData(query.data) ?? []).slice().sort((a, b) => a.startAt.localeCompare(b.startAt));
  const professionals = okData(useListProfessionals().data) ?? [];
  const [form, setForm] = useState({ professionalId: '', from: today, to: today, start: '00:00', end: '23:59', reason: '' });
  const [error, setError] = useState<string | null>(null);
  const proName = (id: string) => professionals.find((p) => p.id === id)?.name ?? '';

  const run = async (fn: () => Promise<unknown>) => {
    try {
      await fn();
      setError(null);
      void query.refetch();
    } catch (e) {
      setError(apiMessage(e, t('error')));
    }
  };
  const create = () =>
    run(() =>
      createScheduleBlock({
        professionalId: form.professionalId,
        startAt: new Date(`${form.from}T${form.start}:00`).toISOString(),
        endAt: new Date(`${form.to}T${form.end}:00`).toISOString(),
        reason: form.reason.trim() || null,
      }),
    );

  return (
    <Stack spacing={1.5} sx={{ pt: 2 }}>
      <Typography variant="h6">{t('blocksTitle')}</Typography>
      <Typography variant="body2" color="text.secondary">
        {t('blocksHint')}
      </Typography>
      {error && <Alert severity="error">{error}</Alert>}
      <Paper variant="outlined" sx={{ p: 2 }}>
        <Stack spacing={1}>
          <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1}>
            <TextField select size="small" label={t('professional')} value={form.professionalId} onChange={(e) => setForm({ ...form, professionalId: e.target.value })} sx={{ flex: 1, minWidth: 180 }}>
              {professionals.map((p) => (
                <MenuItem key={p.id} value={p.id}>
                  {p.name}
                </MenuItem>
              ))}
            </TextField>
            <TextField size="small" label={t('blockReason')} value={form.reason} onChange={(e) => setForm({ ...form, reason: e.target.value })} sx={{ flex: 1, minWidth: 180 }} />
          </Stack>
          <Stack direction="row" spacing={1} flexWrap="wrap" useFlexGap>
            <Box sx={{ width: 160 }}>
              <DateField size="small" label={t('from')} value={form.from} onChange={(v) => setForm({ ...form, from: v, to: form.to < v ? v : form.to })} />
            </Box>
            <TextField size="small" type="time" label={t('time')} value={form.start} onChange={(e) => setForm({ ...form, start: e.target.value })} sx={{ width: 120 }} slotProps={{ inputLabel: { shrink: true } }} />
            <Box sx={{ width: 160 }}>
              <DateField size="small" label={t('to')} value={form.to} onChange={(v) => setForm({ ...form, to: v })} />
            </Box>
            <TextField size="small" type="time" label={t('time')} value={form.end} onChange={(e) => setForm({ ...form, end: e.target.value })} sx={{ width: 120 }} slotProps={{ inputLabel: { shrink: true } }} />
            <Button variant="contained" disabled={!form.professionalId || !form.from || !form.to} onClick={() => void create()}>
              {t('addBlock')}
            </Button>
          </Stack>
        </Stack>
      </Paper>
      {blocks.length === 0 && <Typography color="text.secondary">{t('blocksEmpty')}</Typography>}
      {blocks.map((b) => (
        <Paper key={b.id} variant="outlined" sx={{ p: 1.25, display: 'flex', alignItems: 'center', gap: 1 }}>
          <Box sx={{ flex: 1 }}>
            <Typography fontWeight={600}>
              {proName(b.professionalId)}
              {b.reason ? ` · ${b.reason}` : ''}
            </Typography>
            <Typography variant="body2" color="text.secondary">
              {formatDate(b.startAt).slice(0, 5)} {formatTime(b.startAt)} – {formatDate(b.endAt).slice(0, 5)} {formatTime(b.endAt)}
            </Typography>
          </Box>
          <IconButton aria-label={t('removeBlock')} onClick={() => void run(() => deleteScheduleBlock(b.id))}>
            <DeleteOutlineIcon />
          </IconButton>
        </Paper>
      ))}
    </Stack>
  );
}
