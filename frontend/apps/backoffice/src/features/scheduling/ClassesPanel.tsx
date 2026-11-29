'use client';

import AddIcon from '@mui/icons-material/Add';
import ChevronLeftIcon from '@mui/icons-material/ChevronLeft';
import ChevronRightIcon from '@mui/icons-material/ChevronRight';
import Alert from '@mui/material/Alert';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Chip from '@mui/material/Chip';
import IconButton from '@mui/material/IconButton';
import MenuItem from '@mui/material/MenuItem';
import Paper from '@mui/material/Paper';
import Stack from '@mui/material/Stack';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import {
  bookClass,
  cancelClassBooking,
  cancelClassSession,
  checkInClassBooking,
  createClassSessions,
  okData,
  useListClassBookings,
  useListClassSessions,
  useListProfessionals,
  useListSchedulingResources,
  useSearchCatalogItems,
  type ClassSessionDto,
} from '@orbe/api-client';
import { DateField, EmptyState, PhoneField, ResponsiveDialog, StatusChip } from '@orbe/ui';
import { formatDate, formatTime } from '@orbe/utils';
import { useTranslations } from 'next-intl';
import { useState } from 'react';
import { apiMessage } from '@/features/storefront/store';
import { localDate, shiftDate, spanRange, weekDays } from './agenda';

type T = ReturnType<typeof useTranslations<'agenda'>>;

const BOOKING_TONE: Record<string, 'neutral' | 'info' | 'warning' | 'success' | 'danger'> = {
  Booked: 'info',
  Waitlisted: 'warning',
  CheckedIn: 'success',
  Canceled: 'neutral',
};

/** Turmas / aulas coletivas (F9-BE-11): grade da semana, lotação, lista de espera e presença. */
export function ClassesPanel() {
  const t = useTranslations('agenda');
  const [date, setDate] = useState(localDate(new Date()));
  const week = weekDays(date);
  const range = spanRange(week);
  const query = useListClassSessions({ from: range.from, to: range.to });
  const sessions = okData(query.data) ?? [];
  const professionals = okData(useListProfessionals().data) ?? [];
  const [creating, setCreating] = useState(false);
  const [open, setOpen] = useState<ClassSessionDto | null>(null);
  const proName = (id: string) => professionals.find((p) => p.id === id)?.name ?? '';
  const weekday = (d: string) => t('weekdays').split(',')[new Date(`${d}T12:00:00`).getDay()];
  const days = week.filter((d) => sessions.some((s) => localDate(new Date(s.startAt)) === d));

  return (
    <Stack spacing={2}>
      <Stack direction="row" spacing={1} alignItems="center" flexWrap="wrap" useFlexGap>
        <IconButton aria-label={t('previous')} onClick={() => setDate(shiftDate(date, -7))}>
          <ChevronLeftIcon />
        </IconButton>
        <Box sx={{ width: 170 }}>
          <DateField label={t('date')} value={date} onChange={setDate} size="small" />
        </Box>
        <IconButton aria-label={t('next')} onClick={() => setDate(shiftDate(date, 7))}>
          <ChevronRightIcon />
        </IconButton>
        <Box sx={{ flex: 1 }} />
        <Button variant="contained" startIcon={<AddIcon />} onClick={() => setCreating(true)}>
          {t('newClass')}
        </Button>
      </Stack>

      {days.length === 0 && <EmptyState title={t('classesEmpty')} />}
      {days.map((d) => (
        <Box key={d}>
          <Typography variant="subtitle2" color="text.secondary" gutterBottom>
            {weekday(d)} {formatDate(`${d}T12:00:00`).slice(0, 5)}
          </Typography>
          <Stack spacing={0.75}>
            {sessions
              .filter((s) => localDate(new Date(s.startAt)) === d)
              .map((s) => (
                <Paper key={s.id} variant="outlined" onClick={() => setOpen(s)} sx={{ p: 1.25, display: 'flex', gap: 1.5, alignItems: 'center', flexWrap: 'wrap', cursor: 'pointer', opacity: s.status === 'Canceled' ? 0.5 : 1 }}>
                  <Typography fontWeight={700} noWrap sx={{ width: 112 }}>
                    {formatTime(s.startAt)}–{formatTime(s.endAt)}
                  </Typography>
                  <Box sx={{ flex: 1, minWidth: 180 }}>
                    <Typography noWrap>{s.name}</Typography>
                    <Typography variant="body2" color="text.secondary" noWrap>
                      {proName(s.professionalId)}
                    </Typography>
                  </Box>
                  <StatusChip label={t('spots', { booked: s.booked, capacity: s.capacity })} tone={s.booked >= s.capacity ? 'warning' : 'success'} />
                  {s.waitlisted > 0 && <Chip size="small" label={t('waitlistedCount', { count: s.waitlisted })} />}
                  {s.status === 'Canceled' && <StatusChip label={t('classCanceled')} tone="danger" />}
                </Paper>
              ))}
          </Stack>
        </Box>
      ))}

      <NewClassDialog open={creating} date={date} t={t} onClose={() => setCreating(false)} onDone={() => { setCreating(false); void query.refetch(); }} />
      {open && <RosterDialog session={open} t={t} onClose={() => { setOpen(null); void query.refetch(); }} />}
    </Stack>
  );
}

function NewClassDialog({ open, date, t, onClose, onDone }: { open: boolean; date: string; t: T; onClose: () => void; onDone: () => void }) {
  const items = (okData(useSearchCatalogItems({ pageSize: 300 }, { query: { enabled: open } }).data)?.items ?? []).filter((i) => i.type === 'Service');
  const professionals = (okData(useListProfessionals({ query: { enabled: open } }).data) ?? []).filter((p) => p.isActive);
  const resources = (okData(useListSchedulingResources({ query: { enabled: open } }).data) ?? []).filter((r) => r.isActive);
  const [form, setForm] = useState({ itemId: '', professionalId: '', resourceId: '', day: date, time: '07:00', duration: 60, capacity: 8, weeks: 4 });
  const [error, setError] = useState<string | null>(null);
  const [result, setResult] = useState<string | null>(null);

  const submit = async () => {
    try {
      const r = okData(
        await createClassSessions({
          serviceItemId: form.itemId,
          professionalId: form.professionalId,
          resourceId: form.resourceId || null,
          startAt: new Date(`${form.day}T${form.time}:00`).toISOString(),
          durationMinutes: form.duration,
          capacity: form.capacity,
          repeatWeeks: form.weeks,
        }),
      );
      const skipped = r?.skipped ?? [];
      if (skipped.length === 0) {
        onDone();
        return;
      }
      setError(null);
      setResult(`${t('classesCreated', { count: r?.created.length ?? 0 })} ${t('classesSkipped', { dates: skipped.map((s) => formatDate(s).slice(0, 5)).join(', ') })}`);
    } catch (e) {
      setError(apiMessage(e, t('error')));
    }
  };

  return (
    <ResponsiveDialog
      open={open}
      title={t('newClass')}
      onClose={onClose}
      actions={
        <Button variant="contained" disabled={!form.itemId || !form.professionalId || !form.day || !form.time} onClick={() => void submit()}>
          {t('save')}
        </Button>
      }
    >
      <Stack spacing={1.5} sx={{ minWidth: { sm: 440 } }}>
        {error && <Alert severity="error">{error}</Alert>}
        {result && <Alert severity="warning">{result}</Alert>}
        <TextField select label={t('classService')} value={form.itemId} onChange={(e) => setForm({ ...form, itemId: e.target.value })}>
          {items.map((i) => (
            <MenuItem key={i.id} value={i.id}>
              {i.name}
            </MenuItem>
          ))}
        </TextField>
        <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1.5}>
          <TextField select label={t('instructor')} value={form.professionalId} onChange={(e) => setForm({ ...form, professionalId: e.target.value })} sx={{ flex: 1, minWidth: 180 }}>
            {professionals.map((p) => (
              <MenuItem key={p.id} value={p.id}>
                {p.name}
              </MenuItem>
            ))}
          </TextField>
          <TextField select label={t('resource')} value={form.resourceId} onChange={(e) => setForm({ ...form, resourceId: e.target.value })} sx={{ flex: 1, minWidth: 180 }} slotProps={{ select: { displayEmpty: true }, inputLabel: { shrink: true } }}>
            <MenuItem value="">{t('noRoom')}</MenuItem>
            {resources.map((r) => (
              <MenuItem key={r.id} value={r.id}>
                {r.name}
              </MenuItem>
            ))}
          </TextField>
        </Stack>
        <Stack direction="row" spacing={1.5}>
          <Box sx={{ flex: 1 }}>
            <DateField label={t('date')} value={form.day} onChange={(v) => setForm({ ...form, day: v })} />
          </Box>
          <TextField type="time" label={t('time')} value={form.time} onChange={(e) => setForm({ ...form, time: e.target.value })} sx={{ width: 140, flexShrink: 0 }} slotProps={{ inputLabel: { shrink: true } }} />
        </Stack>
        <Stack direction="row" spacing={1.5}>
          <TextField type="number" label={t('duration')} value={form.duration} onChange={(e) => setForm({ ...form, duration: Number(e.target.value) || 0 })} />
          <TextField type="number" label={t('capacity')} value={form.capacity} onChange={(e) => setForm({ ...form, capacity: Number(e.target.value) || 0 })} />
          <TextField type="number" label={t('repeatWeeks')} value={form.weeks} onChange={(e) => setForm({ ...form, weeks: Math.min(26, Math.max(1, Number(e.target.value) || 1)) })} />
        </Stack>
      </Stack>
    </ResponsiveDialog>
  );
}

function RosterDialog({ session, t, onClose }: { session: ClassSessionDto; t: T; onClose: () => void }) {
  const query = useListClassBookings(session.id);
  const bookings = okData(query.data) ?? [];
  const [name, setName] = useState('');
  const [phone, setPhone] = useState('');
  const [error, setError] = useState<string | null>(null);
  const active = session.status !== 'Canceled';
  const run = async (fn: () => Promise<unknown>) => {
    try {
      await fn();
      setError(null);
      void query.refetch();
    } catch (e) {
      setError(apiMessage(e, t('error')));
    }
  };

  return (
    <ResponsiveDialog open title={`${session.name} · ${formatDate(session.startAt).slice(0, 5)} ${formatTime(session.startAt)}`} onClose={onClose}>
      <Stack spacing={1.5} sx={{ minWidth: { sm: 460 } }}>
        {error && <Alert severity="error">{error}</Alert>}
        <Typography color="text.secondary">
          {t('spots', { booked: bookings.filter((b) => b.status === 'Booked' || b.status === 'CheckedIn').length, capacity: session.capacity })}
        </Typography>
        {active && (
          <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1}>
            <TextField size="small" label={t('customer')} value={name} onChange={(e) => setName(e.target.value)} sx={{ flex: 1, minWidth: 160 }} />
            <Box sx={{ width: { sm: 170 }, flexShrink: 0 }}>
              <PhoneField size="small" label={t('phone')} value={phone} onChange={setPhone} />
            </Box>
            <Button
              variant="contained"
              sx={{ whiteSpace: 'nowrap', flexShrink: 0 }}
              disabled={!name.trim() || phone.replace(/\D/g, '').length < 10}
              onClick={() =>
                void run(async () => {
                  await bookClass(session.id, { customerName: name, customerPhone: phone });
                  setName('');
                  setPhone('');
                })
              }
            >
              {t('addStudent')}
            </Button>
          </Stack>
        )}
        {bookings.length === 0 && <Typography color="text.secondary">{t('rosterEmpty')}</Typography>}
        {bookings.map((b) => (
          <Paper key={b.id} variant="outlined" sx={{ p: 1, display: 'flex', alignItems: 'center', gap: 1, flexWrap: 'wrap', opacity: b.status === 'Canceled' ? 0.5 : 1 }}>
            <Box sx={{ flex: 1, minWidth: 160 }}>
              <Typography fontWeight={600}>{b.customerName}</Typography>
              <Typography variant="body2" color="text.secondary">
                {b.customerPhone}
                {b.packageBalanceId ? ` · ${t('packageCredit')}` : ''}
              </Typography>
            </Box>
            <StatusChip label={t(`booking_${b.status as 'Booked'}`)} tone={BOOKING_TONE[b.status] ?? 'neutral'} />
            {b.status === 'Booked' && <Button size="small" onClick={() => void run(() => checkInClassBooking(b.id))}>{t('presence')}</Button>}
            {(b.status === 'Booked' || b.status === 'Waitlisted') && (
              <Button size="small" color="error" onClick={() => void run(() => cancelClassBooking(b.id))}>
                {t('cancelSpot')}
              </Button>
            )}
          </Paper>
        ))}
        {active && (
          <Box>
            <Button color="error" onClick={() => void run(async () => { await cancelClassSession(session.id); onClose(); })}>
              {t('cancelClass')}
            </Button>
          </Box>
        )}
      </Stack>
    </ResponsiveDialog>
  );
}
