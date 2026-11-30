'use client';

import AddIcon from '@mui/icons-material/Add';
import ChevronLeftIcon from '@mui/icons-material/ChevronLeft';
import ChevronRightIcon from '@mui/icons-material/ChevronRight';
import DeleteOutlineIcon from '@mui/icons-material/DeleteOutline';
import Alert from '@mui/material/Alert';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Checkbox from '@mui/material/Checkbox';
import Chip from '@mui/material/Chip';
import FormControlLabel from '@mui/material/FormControlLabel';
import IconButton from '@mui/material/IconButton';
import MenuItem from '@mui/material/MenuItem';
import Paper from '@mui/material/Paper';
import Stack from '@mui/material/Stack';
import Switch from '@mui/material/Switch';
import Tab from '@mui/material/Tab';
import Tabs from '@mui/material/Tabs';
import ToggleButton from '@mui/material/ToggleButton';
import ToggleButtonGroup from '@mui/material/ToggleButtonGroup';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import {
  addToWaitlist,
  changeAppointmentStatus,
  closeCommissions,
  completeAppointment,
  createAppointment,
  createProfessional,
  createRecurringAppointments,
  createSchedulingResource,
  createServicePackage,
  okData,
  removeFromWaitlist,
  rescheduleAppointment,
  saveBookableService,
  sendAppointmentReminders,
  updateProfessional,
  updateSchedulingResource,
  updateSchedulingSettings,
  useGetCommissionStatement,
  useGetSchedulingCalendar,
  useGetSchedulingSettings,
  useGetSchedulingSlots,
  useListBookableServices,
  useListCommissionClosings,
  useListMembers,
  useListProfessionals,
  useGetMeContext,
  useListSchedulingResources,
  useListServicePackages,
  useListWaitlist,
  useSearchCatalogItems,
  type AppointmentDto,
  type BookableServiceDto,
  type ProfessionalDto,
} from '@orbe/api-client';
import { DateField, EmptyState, ErrorState, LoadingSkeleton, PhoneField, ResponsiveDialog, StatusChip } from '@orbe/ui';
import { formatDate, formatMoney, formatTime } from '@orbe/utils';
import { useTranslations } from 'next-intl';
import { useEffect, useMemo, useRef, useState, type DragEvent } from 'react';
import { apiMessage } from '@/features/storefront/store';
import { can } from '@/lib/permissions';
import { BlocksPanel } from './BlocksPanel';
import { RecordsDialog } from './RecordsDialog';
import { dayRange, dropTime, layoutDay, layoutDays, localDate, monthGrid, shiftDate, shiftMonth, spanRange, weekDays } from './agenda';

type T = ReturnType<typeof useTranslations<'agenda'>>;

const TONE: Record<string, 'neutral' | 'info' | 'warning' | 'success' | 'danger'> = {
  Pending: 'warning',
  Scheduled: 'info',
  Confirmed: 'success',
  CheckedIn: 'success',
  InService: 'info',
  Completed: 'neutral',
  Canceled: 'danger',
  NoShow: 'danger',
  Expired: 'neutral',
};

const HOUR_PX = 64;

type View = 'day' | 'week' | 'month' | 'list';

/** Só dá para arrastar o que ainda não começou. */
const MOVABLE = ['Pending', 'Scheduled', 'Confirmed'];

function HourRail({ hours, header }: { hours: number[]; header: number }) {
  return (
    <Box sx={{ width: 52, flexShrink: 0, pt: `${header}px` }}>
      {hours.map((h) => (
        <Typography key={h} variant="caption" color="text.secondary" sx={{ display: 'block', height: HOUR_PX, textAlign: 'right', pr: 1 }}>
          {String(h).padStart(2, '0')}:00
        </Typography>
      ))}
    </Box>
  );
}

function HourLines({ count }: { count: number }) {
  return (
    <>
      {Array.from({ length: count }, (_, i) => (
        <Box key={i} sx={{ position: 'absolute', top: i * HOUR_PX, left: 0, right: 0, borderTop: 1, borderColor: 'divider', opacity: 0.6, pointerEvents: 'none' }} />
      ))}
    </>
  );
}

/**
 * Agenda (F9-FE-01/02): dia por profissional (abas no celular), semana, mês e lista; no desktop, arrastar o card
 * remarca (mesma validação do botão Remarcar); novo agendamento em 3 passos.
 */
export function AgendaDay() {
  const t = useTranslations('agenda');
  const [view, setView] = useState<View>('day');
  const [date, setDate] = useState(localDate(new Date()));
  const [mobilePro, setMobilePro] = useState(0);
  const [filterPro, setFilterPro] = useState('');
  const [byResource, setByResource] = useState(false);
  const professionalsQuery = useListProfessionals();
  const professionals = (okData(professionalsQuery.data) ?? []).filter((p) => p.isActive);
  const resources = (okData(useListSchedulingResources().data) ?? []).filter((r) => r.isActive);
  const step = okData(useGetSchedulingSettings().data)?.slotStepMinutes ?? 10;
  const week = weekDays(date);
  const grid = monthGrid(date);
  const range = view === 'day' ? dayRange(date) : view === 'month' ? spanRange(grid.flat()) : spanRange(week);
  const calendar = useGetSchedulingCalendar({ from: range.from, to: range.to }, { query: { refetchInterval: 15000 } });
  const appointments = useMemo(() => (okData(calendar.data) ?? []).filter((a) => a.status !== 'Canceled' && a.status !== 'Expired'), [calendar.data]);
  const visible = view === 'day' || !filterPro ? appointments : appointments.filter((a) => a.professionalId === filterPro);
  const [creating, setCreating] = useState<{ professionalId: string | null } | null>(null);
  const [open, setOpen] = useState<AppointmentDto | null>(null);
  const [notice, setNotice] = useState<{ ok: boolean; text: string } | null>(null);
  const grab = useRef(0);
  const today = localDate(new Date());

  // Só diz "cadastre os profissionais" quando a lista carregou vazia; carregando ou com erro, mostra o estado certo.
  if (professionalsQuery.isPending) return <LoadingSkeleton />;
  if (!professionalsQuery.data || professionalsQuery.isError) return <ErrorState onRetry={() => void professionalsQuery.refetch()} />;
  if (professionals.length === 0) return <EmptyState title={t('noProfessionals')} />;

  const weekday = (d: string) => t('weekdays').split(',')[new Date(`${d}T12:00:00`).getDay()];
  const dayLabel = (d: string) => `${weekday(d)} ${formatDate(`${d}T12:00:00`).slice(0, 5)}`;
  const proName = (id: string) => professionals.find((p) => p.id === id)?.name ?? '';
  const move = (n: number) => setDate(view === 'day' ? shiftDate(date, n) : view === 'month' ? shiftMonth(date, n) : shiftDate(date, 7 * n));

  const reschedule = async (id: string, professionalId: string, startAt: string) => {
    try {
      await rescheduleAppointment(id, { professionalId, startAt });
      setNotice({ ok: true, text: t('rescheduled', { time: `${formatDate(startAt).slice(0, 5)} ${formatTime(startAt)}` }) });
    } catch (e) {
      setNotice({ ok: false, text: apiMessage(e, t('error')) });
    }
    void calendar.refetch();
  };

  /** Lembretes por WhatsApp dos agendamentos de amanhã (F9-BE-09), um por agendamento. */
  const sendReminders = async () => {
    try {
      const r = okData(await sendAppointmentReminders({ date: shiftDate(today, 1) }));
      setNotice({ ok: true, text: t('remindersSent', { count: r?.sent ?? 0 }) });
    } catch (e) {
      setNotice({ ok: false, text: apiMessage(e, t('error')) });
    }
  };

  /** Solta na coluna (dia + profissional): o topo do card, não o ponteiro, define o novo horário. */
  const dropOn = (day: string, professionalId: string | null, firstHour: number) => (e: DragEvent<HTMLElement>) => {
    e.preventDefault();
    const [id, from] = e.dataTransfer.getData('text/plain').split('|');
    if (!id || !from) return;
    const rect = e.currentTarget.getBoundingClientRect();
    void reschedule(id, professionalId ?? from, dropTime(day, firstHour, e.clientY - rect.top - grab.current, HOUR_PX, step));
  };
  const allowDrop = (e: DragEvent<HTMLElement>) => e.preventDefault();

  const card = (a: AppointmentDto, top: number, height: number, subtitle: string) => (
    <Paper
      key={a.id}
      elevation={2}
      draggable={MOVABLE.includes(a.status)}
      onDragStart={(e) => {
        grab.current = e.clientY - e.currentTarget.getBoundingClientRect().top;
        e.dataTransfer.setData('text/plain', `${a.id}|${a.professionalId}`);
        e.dataTransfer.effectAllowed = 'move';
      }}
      onClick={(e) => {
        e.stopPropagation();
        setOpen(a);
      }}
      sx={{ position: 'absolute', top: top * HOUR_PX, height: Math.max(height * HOUR_PX - 2, 22), left: 4, right: 4, p: 0.75, overflow: 'hidden', cursor: MOVABLE.includes(a.status) ? 'grab' : 'pointer', borderLeft: 4, borderColor: TONE[a.status] === 'warning' ? 'warning.main' : TONE[a.status] === 'success' ? 'success.main' : 'primary.main' }}
    >
      <Typography variant="caption" fontWeight={700} display="block" noWrap>
        {formatTime(a.startAt)} · {a.customerName}
      </Typography>
      <Typography variant="caption" color="text.secondary" display="block" noWrap>
        {subtitle}
      </Typography>
    </Paper>
  );

  const dayView = () => {
    const layout = layoutDay(appointments, date);
    // Colunas por profissional (criar/arrastar) ou por sala/equipamento (só leitura: a sala vem do serviço).
    const columns = byResource && resources.length > 0
      ? resources.map((r) => ({ key: r.id, name: r.name, color: undefined as string | undefined, professionalId: null as string | null, has: (a: AppointmentDto) => a.resourceId === r.id }))
      : professionals.map((p) => ({ key: p.id, name: p.name, color: p.color ?? undefined, professionalId: p.id as string | null, has: (a: AppointmentDto) => a.professionalId === p.id }));
    const current = Math.min(mobilePro, columns.length - 1);
    return (
      <>
        <Tabs value={current} onChange={(_, v: number) => setMobilePro(v)} variant="scrollable" sx={{ display: { md: 'none' } }}>
          {columns.map((c) => (
            <Tab key={c.key} label={c.name} />
          ))}
        </Tabs>
        <Paper variant="outlined" sx={{ display: 'flex', overflowX: 'auto' }}>
          <HourRail hours={layout.hours} header={40} />
          {columns.map((c, index) => (
            <Box key={c.key} sx={{ flex: 1, minWidth: 180, borderLeft: 1, borderColor: 'divider', display: { xs: index === current ? 'block' : 'none', md: 'block' } }}>
              <Box sx={{ height: 40, display: 'flex', alignItems: 'center', justifyContent: 'center', borderBottom: 1, borderColor: 'divider', bgcolor: c.color }}>
                <Typography fontWeight={700} noWrap>
                  {c.name}
                </Typography>
              </Box>
              <Box
                sx={{ position: 'relative', height: layout.hours.length * HOUR_PX, cursor: c.professionalId ? 'copy' : 'default' }}
                onClick={c.professionalId ? () => setCreating({ professionalId: c.professionalId }) : undefined}
                onDragOver={c.professionalId ? allowDrop : undefined}
                onDrop={c.professionalId ? dropOn(date, c.professionalId, layout.hours[0] ?? 8) : undefined}
              >
                <HourLines count={layout.hours.length} />
                {appointments.filter(c.has).map((a) => {
                  const pos = layout.position(a);
                  return card(a, pos.top, pos.height, c.professionalId ? a.serviceName : `${proName(a.professionalId)} · ${a.serviceName}`);
                })}
              </Box>
            </Box>
          ))}
        </Paper>
      </>
    );
  };

  const weekView = () => {
    const layout = layoutDays(visible, week);
    return (
      <Paper variant="outlined" sx={{ display: 'flex', overflowX: 'auto' }}>
        <HourRail hours={layout.hours} header={40} />
        {week.map((d) => (
          <Box key={d} sx={{ flex: 1, minWidth: 130, borderLeft: 1, borderColor: 'divider' }}>
            <Box sx={{ height: 40, display: 'flex', alignItems: 'center', justifyContent: 'center', borderBottom: 1, borderColor: 'divider', cursor: 'pointer' }} onClick={() => { setDate(d); setView('day'); }}>
              <Typography fontWeight={d === today ? 800 : 600} color={d === today ? 'primary' : 'text.primary'} noWrap>
                {dayLabel(d)}
              </Typography>
            </Box>
            <Box sx={{ position: 'relative', height: layout.hours.length * HOUR_PX, cursor: 'copy' }} onClick={() => { setDate(d); setCreating({ professionalId: filterPro || null }); }} onDragOver={allowDrop} onDrop={dropOn(d, null, layout.hours[0] ?? 8)}>
              <HourLines count={layout.hours.length} />
              {visible.filter((a) => localDate(new Date(a.startAt)) === d).map((a) => {
                const pos = layout.position(a);
                return card(a, pos.top, pos.height, `${proName(a.professionalId)} · ${a.serviceName}`);
              })}
            </Box>
          </Box>
        ))}
      </Paper>
    );
  };

  const monthView = () => (
    <Paper variant="outlined" sx={{ display: 'grid', gridTemplateColumns: 'repeat(7, minmax(0, 1fr))' }}>
      {week.map((d) => (
        <Typography key={d} variant="caption" fontWeight={700} color="text.secondary" sx={{ p: 0.75, textAlign: 'center', borderBottom: 1, borderColor: 'divider' }}>
          {weekday(d)}
        </Typography>
      ))}
      {grid.flat().map((d) => {
        const items = visible.filter((a) => localDate(new Date(a.startAt)) === d);
        return (
          <Box
            key={d}
            onClick={() => { setDate(d); setView('day'); }}
            sx={{ minHeight: { xs: 64, md: 104 }, p: 0.5, borderBottom: 1, borderRight: 1, borderColor: 'divider', cursor: 'pointer', opacity: d.slice(0, 7) === date.slice(0, 7) ? 1 : 0.45, '&:hover': { bgcolor: 'action.hover' } }}
          >
            <Typography variant="caption" fontWeight={d === today ? 800 : 500} color={d === today ? 'primary' : 'text.primary'}>
              {Number(d.slice(8))}
            </Typography>
            <Box sx={{ display: { xs: 'none', md: 'block' } }}>
              {items.slice(0, 3).map((a) => (
                <Typography key={a.id} variant="caption" display="block" noWrap>
                  {formatTime(a.startAt)} {a.customerName}
                </Typography>
              ))}
              {items.length > 3 && (
                <Typography variant="caption" color="text.secondary">
                  {t('moreCount', { count: items.length - 3 })}
                </Typography>
              )}
            </Box>
            {items.length > 0 && <Chip size="small" label={items.length} sx={{ display: { md: 'none' }, height: 18 }} />}
          </Box>
        );
      })}
    </Paper>
  );

  const listView = () => {
    const days = week.filter((d) => visible.some((a) => localDate(new Date(a.startAt)) === d));
    if (days.length === 0) return <EmptyState title={t('noAppointments')} />;
    return (
      <Stack spacing={2}>
        {days.map((d) => (
          <Box key={d}>
            <Typography variant="subtitle2" color={d === today ? 'primary' : 'text.secondary'} gutterBottom>
              {dayLabel(d)}
            </Typography>
            <Stack spacing={0.75}>
              {visible.filter((a) => localDate(new Date(a.startAt)) === d).sort((x, y) => x.startAt.localeCompare(y.startAt)).map((a) => (
                <Paper key={a.id} variant="outlined" onClick={() => setOpen(a)} sx={{ p: 1.25, display: 'flex', gap: 1.5, alignItems: 'center', cursor: 'pointer', flexWrap: 'wrap' }}>
                  <Typography fontWeight={700} noWrap sx={{ width: 112 }}>
                    {formatTime(a.startAt)}–{formatTime(a.endAt)}
                  </Typography>
                  <Box sx={{ flex: 1, minWidth: 180 }}>
                    <Typography noWrap>{a.customerName}</Typography>
                    <Typography variant="body2" color="text.secondary" noWrap>
                      {a.serviceName} · {proName(a.professionalId)}
                    </Typography>
                  </Box>
                  <StatusChip label={t(`status${a.status as 'Scheduled'}`)} tone={TONE[a.status] ?? 'neutral'} />
                </Paper>
              ))}
            </Stack>
          </Box>
        ))}
      </Stack>
    );
  };

  const views: View[] = ['day', 'week', 'month', 'list'];
  return (
    <Stack spacing={2}>
      <Stack direction="row" spacing={1} alignItems="center" flexWrap="wrap" useFlexGap>
        <IconButton aria-label={t('previous')} onClick={() => move(-1)}>
          <ChevronLeftIcon />
        </IconButton>
        <Box sx={{ width: 170 }}>
          <DateField label={t('date')} value={date} onChange={setDate} size="small" />
        </Box>
        <IconButton aria-label={t('next')} onClick={() => move(1)}>
          <ChevronRightIcon />
        </IconButton>
        <Button onClick={() => setDate(today)}>{t('today')}</Button>
        <ToggleButtonGroup size="small" exclusive value={view} onChange={(_, v: View | null) => v && setView(v)}>
          {views.map((v) => (
            <ToggleButton key={v} value={v}>
              {t(`view_${v}`)}
            </ToggleButton>
          ))}
        </ToggleButtonGroup>
        {view === 'day' && resources.length > 0 && (
          <ToggleButtonGroup size="small" exclusive value={byResource ? 'res' : 'pro'} onChange={(_, v: string | null) => v && setByResource(v === 'res')}>
            <ToggleButton value="pro">{t('byProfessional')}</ToggleButton>
            <ToggleButton value="res">{t('byResource')}</ToggleButton>
          </ToggleButtonGroup>
        )}
        {view !== 'day' && (
          <TextField select size="small" label={t('professional')} value={filterPro} onChange={(e) => setFilterPro(e.target.value)} sx={{ minWidth: 180 }} slotProps={{ select: { displayEmpty: true }, inputLabel: { shrink: true } }}>
            <MenuItem value="">{t('allProfessionals')}</MenuItem>
            {professionals.map((p) => (
              <MenuItem key={p.id} value={p.id}>
                {p.name}
              </MenuItem>
            ))}
          </TextField>
        )}
        <Box sx={{ flex: 1 }} />
        <Button onClick={() => void sendReminders()}>{t('sendReminders')}</Button>
        <Button variant="contained" startIcon={<AddIcon />} onClick={() => setCreating({ professionalId: view === 'day' ? null : filterPro || null })}>
          {t('newAppointment')}
        </Button>
      </Stack>
      {(view === 'day' || view === 'week') && (
        <Typography variant="caption" color="text.secondary" sx={{ display: { xs: 'none', md: 'block' } }}>
          {t('dragHint')}
        </Typography>
      )}
      {notice && (
        <Alert severity={notice.ok ? 'success' : 'error'} onClose={() => setNotice(null)}>
          {notice.text}
        </Alert>
      )}

      {view === 'day' && dayView()}
      {view === 'week' && weekView()}
      {view === 'month' && monthView()}
      {view === 'list' && listView()}

      <NewAppointmentDialog value={creating} date={date} professionals={professionals} t={t} onClose={() => setCreating(null)} onDone={() => { setCreating(null); void calendar.refetch(); }} />
      <AppointmentDialog appointment={open} professionals={professionals} t={t} onClose={() => setOpen(null)} onChanged={() => { setOpen(null); void calendar.refetch(); }} />
    </Stack>
  );
}

function NewAppointmentDialog({ value, date, professionals, t, onClose, onDone }: { value: { professionalId: string | null } | null; date: string; professionals: ProfessionalDto[]; t: T; onClose: () => void; onDone: () => void }) {
  const services = okData(useListBookableServices({ query: { enabled: Boolean(value) } }).data) ?? [];
  const [serviceId, setServiceId] = useState('');
  const [professionalId, setProfessionalId] = useState('');
  const [day, setDay] = useState(date);
  const [start, setStart] = useState('');
  const [name, setName] = useState('');
  const [phone, setPhone] = useState('');
  const [error, setError] = useState<string | null>(null);
  const [repeat, setRepeat] = useState(false);
  const [interval, setIntervalDays] = useState(7);
  const [count, setCount] = useState(4);
  const [result, setResult] = useState<string | null>(null);
  const [address, setAddress] = useState('');
  const [variantId, setVariantId] = useState('');

  useEffect(() => {
    if (value) {
      setProfessionalId(value.professionalId ?? '');
      setDay(date);
      setStart('');
      setError(null);
      setResult(null);
      setRepeat(false);
    }
  }, [value, date]);

  const selected = services.find((s) => s.itemId === serviceId);
  const atHome = selected?.atHome ?? false;
  const variants = selected?.variants ?? [];
  const needsVariant = variants.length > 0 && !variantId;
  const slots = okData(useGetSchedulingSlots({ serviceItemId: serviceId, professionalId: professionalId || undefined, date: day, variantId: variantId || undefined }, { query: { enabled: Boolean(value && serviceId && !needsVariant) } }).data) ?? [];

  const submit = async () => {
    try {
      if (repeat) {
        // F9-BE-06: mesmo horário a cada N dias; os que batem com outro agendamento voltam como "não agendados".
        const r = okData(await createRecurringAppointments({ serviceItemId: serviceId, professionalId, startAt: start, intervalDays: interval, count, customerName: name, customerPhone: phone, notes: null, address: atHome ? address : null, variantId: variantId || null }));
        const skipped = r?.skipped ?? [];
        if (skipped.length === 0) {
          onDone();
          return;
        }
        setError(null);
        setResult(`${t('recurringCreated', { count: r?.created.length ?? 0 })} ${t('recurringSkipped', { dates: skipped.map((s) => `${formatDate(s).slice(0, 5)} ${formatTime(s)}`).join(', ') })}`);
        return;
      }
      await createAppointment({ serviceItemId: serviceId, professionalId: professionalId || null, startAt: start, customerName: name, customerPhone: phone, customerId: null, notes: null, address: atHome ? address : null, variantId: variantId || null });
      setName('');
      setAddress('');
      setPhone('');
      onDone();
    } catch (e) {
      setError(apiMessage(e, t('error')));
    }
  };

  return (
    <ResponsiveDialog open={Boolean(value)} title={t('newAppointment')} onClose={onClose} actions={<Button variant="contained" disabled={!serviceId || needsVariant || !start || !name || !phone || (repeat && !professionalId) || (atHome && !address.trim())} onClick={() => void submit()}>{t('book')}</Button>}>
      <Stack spacing={1.5} sx={{ minWidth: { sm: 440 } }}>
        {error && <Alert severity="error">{error}</Alert>}
        {result && <Alert severity="warning">{result}</Alert>}
        <TextField select label={t('service')} value={serviceId} onChange={(e) => { setServiceId(e.target.value); setVariantId(''); setStart(''); }}>
          {services.map((s) => (
            <MenuItem key={s.itemId} value={s.itemId}>
              {s.name} · {s.durationMinutes} min · {formatMoney(s.price)}
            </MenuItem>
          ))}
        </TextField>
        {variants.length > 0 && (
          <TextField select label={t('variant')} value={variantId} onChange={(e) => { setVariantId(e.target.value); setStart(''); }}>
            {variants.map((v) => (
              <MenuItem key={v.variantId} value={v.variantId}>
                {v.label} · {v.durationMinutes} min · {formatMoney(v.price)}
              </MenuItem>
            ))}
          </TextField>
        )}
        <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1.5}>
          <TextField select label={t('professional')} value={professionalId} onChange={(e) => { setProfessionalId(e.target.value); setStart(''); }} sx={{ flex: 1, minWidth: 200 }} slotProps={{ select: { displayEmpty: true }, inputLabel: { shrink: true } }}>
            <MenuItem value="">{t('anyProfessional')}</MenuItem>
            {professionals.map((p) => (
              <MenuItem key={p.id} value={p.id}>
                {p.name}
              </MenuItem>
            ))}
          </TextField>
          <Box sx={{ flex: 1 }}>
            <DateField label={t('date')} value={day} onChange={(v) => { setDay(v); setStart(''); }} />
          </Box>
        </Stack>
        {serviceId && (
          <Box>
            <Typography variant="subtitle2" gutterBottom>
              {t('pickTime')}
            </Typography>
            {slots.length === 0 ? (
              <Typography color="text.secondary">{t('noSlots')}</Typography>
            ) : (
              <Stack direction="row" spacing={0.75} flexWrap="wrap" useFlexGap>
                {slots.map((s) => (
                  <Chip key={s.start} label={formatTime(s.start)} color={start === s.start ? 'primary' : 'default'} onClick={() => setStart(s.start)} />
                ))}
              </Stack>
            )}
          </Box>
        )}
        <TextField label={t('customer')} value={name} onChange={(e) => setName(e.target.value)} />
        <PhoneField label={t('phone')} value={phone} onChange={setPhone} />
        {atHome && <TextField label={t('address')} value={address} onChange={(e) => setAddress(e.target.value)} required />}
        <FormControlLabel control={<Switch checked={repeat} onChange={(e) => setRepeat(e.target.checked)} />} label={t('repeat')} />
        {repeat && (
          <Stack direction="row" spacing={1}>
            <TextField select size="small" label={t('repeatEvery')} value={interval} onChange={(e) => setIntervalDays(Number(e.target.value))} sx={{ flex: 1 }}>
              {[7, 14, 28].map((d) => (
                <MenuItem key={d} value={d}>
                  {t(`repeat${d as 7}`)}
                </MenuItem>
              ))}
            </TextField>
            <TextField size="small" type="number" label={t('repeatCount')} value={count} onChange={(e) => setCount(Math.min(52, Math.max(2, Number(e.target.value) || 2)))} sx={{ width: 130 }} />
          </Stack>
        )}
        {repeat && !professionalId && <Typography variant="body2" color="warning.main">{t('repeatNeedsProfessional')}</Typography>}
      </Stack>
    </ResponsiveDialog>
  );
}

function AppointmentDialog({ appointment, professionals, t, onClose, onChanged }: { appointment: AppointmentDto | null; professionals: ProfessionalDto[]; t: T; onClose: () => void; onChanged: () => void }) {
  const [method, setMethod] = useState('Pix');
  const [error, setError] = useState<string | null>(null);
  const resources = okData(useListSchedulingResources().data) ?? [];
  const granted = okData(useGetMeContext().data)?.permissions;
  const [recordsOpen, setRecordsOpen] = useState(false);
  useEffect(() => {
    setError(null);
    setRecordsOpen(false);
  }, [appointment]);
  if (!appointment) return null;
  const a = appointment;
  const run = async (fn: () => Promise<unknown>) => {
    try {
      await fn();
      onChanged();
    } catch (e) {
      setError(apiMessage(e, t('error')));
    }
  };
  const action = (name: string) => run(() => changeAppointmentStatus(a.id, { action: name, reason: null }));
  const open = !['Completed', 'Canceled', 'NoShow', 'Expired'].includes(a.status);
  const toPay = a.price - (a.depositPaid ? a.deposit : 0);

  return (
    <ResponsiveDialog open title={`${formatTime(a.startAt)} · ${a.customerName}`} onClose={onClose}>
      <Stack spacing={1.5} sx={{ minWidth: { sm: 400 } }}>
        {error && <Alert severity="error">{error}</Alert>}
        <Stack direction="row" spacing={1} alignItems="center">
          <StatusChip label={t(`status${a.status as 'Scheduled'}`)} tone={TONE[a.status] ?? 'neutral'} />
          {a.source === 'online' && <Chip size="small" label={t('online')} />}
        </Stack>
        <Typography>
          {a.serviceName} · {professionals.find((p) => p.id === a.professionalId)?.name} · {formatTime(a.startAt)}–{formatTime(a.endAt)}
        </Typography>
        <Typography color="text.secondary">
          {t('phone')}: {a.customerPhone} · {t('price')}: {formatMoney(a.price)}
          {a.deposit > 0 ? ` · ${t('deposit')}: ${formatMoney(a.deposit)}${a.depositPaid ? ' ✓' : ''}` : ''}
        </Typography>
        {a.address && (
          <Typography>
            {t('address')}: {a.address}
          </Typography>
        )}
        {a.resourceId && (
          <Typography>
            {t('resource')}: {resources.find((r) => r.id === a.resourceId)?.name ?? '—'}
          </Typography>
        )}
        {can(granted, 'scheduling.records.read') && (
          <Box>
            <Button variant="outlined" onClick={() => setRecordsOpen(true)}>
              {t('recordsButton')}
            </Button>
          </Box>
        )}
        {recordsOpen && <RecordsDialog appointment={a} canWrite={can(granted, 'scheduling.records.write')} onClose={() => setRecordsOpen(false)} />}
        {open && (
          <Stack direction="row" spacing={1} flexWrap="wrap" useFlexGap>
            {a.status === 'Pending' && <Button variant="contained" onClick={() => void action('pay-deposit')}>{t('payDeposit')}</Button>}
            {a.status === 'Scheduled' && <Button onClick={() => void action('confirm')}>{t('confirm')}</Button>}
            {['Scheduled', 'Confirmed'].includes(a.status) && <Button onClick={() => void action('check-in')}>{t('checkIn')}</Button>}
            {['Scheduled', 'Confirmed', 'CheckedIn'].includes(a.status) && <Button onClick={() => void action('start')}>{t('start')}</Button>}
            {['Scheduled', 'Confirmed'].includes(a.status) && <Button color="warning" onClick={() => void action('no-show')}>{t('noShow')}</Button>}
            <Button color="error" onClick={() => void action('cancel')}>{t('cancel')}</Button>
          </Stack>
        )}
        {open && a.status !== 'Pending' && (
          <Paper variant="outlined" sx={{ p: 1.5 }}>
            <Stack spacing={1}>
              <TextField select size="small" label={t('payment')} value={method} onChange={(e) => setMethod(e.target.value)}>
                {['Pix', 'Cash', 'CreditCard', 'DebitCard'].map((m) => (
                  <MenuItem key={m} value={m}>
                    {t(`method${m as 'Pix'}`)}
                  </MenuItem>
                ))}
              </TextField>
              <Stack direction="row" spacing={1}>
                <Button variant="contained" color="success" onClick={() => void run(() => completeAppointment(a.id, { usePackage: false, payments: toPay > 0 ? [{ method, amount: toPay, received: null, reference: null }] : [] }))}>
                  {t('complete')} · {formatMoney(toPay)}
                </Button>
                <Button onClick={() => void run(() => completeAppointment(a.id, { usePackage: true, payments: null }))}>{t('usePackage')}</Button>
              </Stack>
            </Stack>
          </Paper>
        )}
      </Stack>
    </ResponsiveDialog>
  );
}

/** Duração por variação do serviço (RN-SCH-06): porte do pet, tamanho do veículo. */
function VariantDurations({ service, t, onSaved }: { service: BookableServiceDto; t: T; onSaved: () => void }) {
  const [minutes, setMinutes] = useState<Record<string, number>>(() => Object.fromEntries(service.variants.map((v) => [v.variantId, v.durationMinutes])));
  const [error, setError] = useState<string | null>(null);
  const save = async () => {
    try {
      await saveBookableService({
        itemId: service.itemId,
        durationMinutes: service.durationMinutes,
        bufferMinutes: service.bufferMinutes,
        depositPercent: service.depositPercent,
        onlineBooking: service.onlineBooking,
        durations: service.durations,
        atHome: service.atHome,
        travelMinutes: service.travelMinutes,
        resourceIds: null,
        variantDurations: Object.entries(minutes).map(([variantId, m]) => ({ variantId, minutes: m })),
      });
      setError(null);
      onSaved();
    } catch (e) {
      setError(apiMessage(e, t('error')));
    }
  };
  return (
    <Stack spacing={1} sx={{ mt: 1 }}>
      {error && <Alert severity="error">{error}</Alert>}
      <Stack direction="row" spacing={1} flexWrap="wrap" useFlexGap alignItems="center">
        {service.variants.map((v) => (
          <TextField key={v.variantId} size="small" type="number" label={`${v.label} (min)`} value={minutes[v.variantId] ?? service.durationMinutes} onChange={(e) => setMinutes({ ...minutes, [v.variantId]: Number(e.target.value) || 0 })} sx={{ width: 150 }} />
        ))}
        <Button size="small" onClick={() => void save()}>
          {t('saveVariantDurations')}
        </Button>
      </Stack>
    </Stack>
  );
}

/** Profissionais: expediente semanal, comissão (F9-FE-03). */
export function ProfessionalsPanel() {
  const t = useTranslations('agenda');
  const query = useListProfessionals();
  const list = okData(query.data);
  const [editing, setEditing] = useState<ProfessionalDto | 'new' | null>(null);
  if (!list) return <LoadingSkeleton />;
  return (
    <Stack spacing={1.5}>
      <Box>
        <Button variant="contained" startIcon={<AddIcon />} onClick={() => setEditing('new')}>
          {t('newProfessional')}
        </Button>
      </Box>
      {list.map((p) => (
        <Paper key={p.id} variant="outlined" sx={{ p: 1.5, cursor: 'pointer' }} onClick={() => setEditing(p)}>
          <Typography fontWeight={700}>{p.name}</Typography>
          <Typography variant="body2" color="text.secondary">
            {t('commission')}: {p.commissionPercent}% · {p.hours.map((h) => `${t('weekdays').split(',')[h.day]} ${h.start}–${h.end}`).join(' · ')}
          </Typography>
        </Paper>
      ))}
      <ProfessionalDialog value={editing} t={t} onClose={() => setEditing(null)} onSaved={() => { setEditing(null); void query.refetch(); }} />
      <BlocksPanel />
    </Stack>
  );
}

function ProfessionalDialog({ value, t, onClose, onSaved }: { value: ProfessionalDto | 'new' | null; t: T; onClose: () => void; onSaved: () => void }) {
  const existing = value && value !== 'new' ? value : null;
  const members = okData(useListMembers({ query: { enabled: Boolean(value) } }).data) ?? [];
  const services = okData(useListBookableServices({ query: { enabled: Boolean(value) } }).data) ?? [];
  const [rules, setRules] = useState<{ serviceItemId: string; percent: number }[]>([]);
  const [userId, setUserId] = useState('');
  const [name, setName] = useState('');
  const [commission, setCommission] = useState(0);
  const [days, setDays] = useState<{ on: boolean; start: string; end: string }[]>([]);
  const [error, setError] = useState<string | null>(null);
  useEffect(() => {
    if (!value) return;
    setName(existing?.name ?? '');
    setUserId(existing?.userId ?? '');
    setRules(existing?.serviceCommissions.map((c) => ({ serviceItemId: c.serviceItemId, percent: c.percent })) ?? []);
    setCommission(existing?.commissionPercent ?? 0);
    setDays(Array.from({ length: 7 }, (_, d) => {
      const h = existing?.hours.find((x) => x.day === d);
      return h ? { on: true, start: h.start, end: h.end } : { on: !existing && d >= 1 && d <= 6, start: '09:00', end: '18:00' };
    }));
    setError(null);
  }, [value, existing]);

  const save = async () => {
    const body = { id: null, name, userId: userId || null, color: existing?.color ?? null, commissionPercent: commission, hours: days.map((d, i) => ({ day: i, start: d.start, end: d.end, on: d.on })).filter((d) => d.on).map(({ day, start, end }) => ({ day, start, end })), serviceIds: null, isActive: true, serviceCommissions: rules.filter((r) => r.serviceItemId) };
    try {
      if (existing) await updateProfessional(existing.id, body);
      else await createProfessional(body);
      onSaved();
    } catch (e) {
      setError(apiMessage(e, t('error')));
    }
  };

  const labels = t('weekdays').split(',');
  return (
    <ResponsiveDialog open={Boolean(value)} title={existing?.name ?? t('newProfessional')} onClose={onClose} actions={<Button variant="contained" disabled={!name.trim()} onClick={() => void save()}>{t('save')}</Button>}>
      <Stack spacing={1.5} sx={{ minWidth: { sm: 420 } }}>
        {error && <Alert severity="error">{error}</Alert>}
        <TextField label={t('name')} value={name} onChange={(e) => setName(e.target.value)} />
        <TextField type="number" label={t('commission')} value={commission} onChange={(e) => setCommission(Number(e.target.value) || 0)} />
        <TextField select label={t('appUser')} value={userId} onChange={(e) => setUserId(e.target.value)} helperText={t('appUserHint')} slotProps={{ select: { displayEmpty: true }, inputLabel: { shrink: true } }}>
          <MenuItem value="">{t('noAppUser')}</MenuItem>
          {members.map((m) => (
            <MenuItem key={m.userId} value={m.userId}>
              {m.name}
              {m.email ? ` · ${m.email}` : ''}
            </MenuItem>
          ))}
        </TextField>
        <Typography variant="subtitle2">{t('serviceCommissions')}</Typography>
        {rules.map((rule, i) => (
          <Stack key={i} direction="row" spacing={1} alignItems="center">
            <TextField select size="small" label={t('service')} value={rule.serviceItemId} onChange={(e) => setRules(rules.map((x, j) => (j === i ? { ...x, serviceItemId: e.target.value } : x)))} sx={{ flex: 1, minWidth: 0 }}>
              {services.map((s) => (
                <MenuItem key={s.itemId} value={s.itemId}>
                  {s.name}
                </MenuItem>
              ))}
            </TextField>
            <TextField size="small" type="number" label="%" value={rule.percent} onChange={(e) => setRules(rules.map((x, j) => (j === i ? { ...x, percent: Number(e.target.value) || 0 } : x)))} sx={{ width: 90, flexShrink: 0 }} />
            <IconButton aria-label={t('removeRule')} onClick={() => setRules(rules.filter((_, j) => j !== i))}>
              <DeleteOutlineIcon />
            </IconButton>
          </Stack>
        ))}
        <Box>
          <Button size="small" startIcon={<AddIcon />} onClick={() => setRules([...rules, { serviceItemId: '', percent: commission }])}>
            {t('addServiceCommission')}
          </Button>
        </Box>
        <Typography variant="subtitle2">{t('hours')}</Typography>
        {days.map((d, i) => (
          <Stack key={i} direction="row" spacing={1} alignItems="center">
            <FormControlLabel sx={{ width: 90 }} control={<Checkbox checked={d.on} onChange={(e) => setDays(days.map((x, j) => (j === i ? { ...x, on: e.target.checked } : x)))} />} label={labels[i]} />
            <TextField size="small" type="time" value={d.start} disabled={!d.on} onChange={(e) => setDays(days.map((x, j) => (j === i ? { ...x, start: e.target.value } : x)))} />
            <TextField size="small" type="time" value={d.end} disabled={!d.on} onChange={(e) => setDays(days.map((x, j) => (j === i ? { ...x, end: e.target.value } : x)))} />
            {!d.on && <Typography variant="caption">{t('dayOff')}</Typography>}
          </Stack>
        ))}
      </Stack>
    </ResponsiveDialog>
  );
}

/** Serviços agendáveis: duração, intervalo, sinal e agendamento online. */
export function ServicesPanel() {
  const t = useTranslations('agenda');
  const query = useListBookableServices();
  const services = okData(query.data) ?? [];
  const items = (okData(useSearchCatalogItems({ pageSize: 300 }).data)?.items ?? []).filter((i) => i.type === 'Service');
  const [form, setForm] = useState({ itemId: '', duration: 30, buffer: 0, deposit: 0, online: true, atHome: false, travel: 30, resourceIds: [] as string[] });
  const resources = okData(useListSchedulingResources().data) ?? [];
  const resourceName = (id: string) => resources.find((r) => r.id === id)?.name ?? '';
  const [error, setError] = useState<string | null>(null);
  const save = async (f = form) => {
    try {
      await saveBookableService({ itemId: f.itemId, durationMinutes: f.duration, bufferMinutes: f.buffer, depositPercent: f.deposit, onlineBooking: f.online, durations: null, atHome: f.atHome, travelMinutes: f.atHome ? f.travel : 0, resourceIds: f.resourceIds });
      setError(null);
      void query.refetch();
    } catch (e) {
      setError(apiMessage(e, t('error')));
    }
  };
  return (
    <Stack spacing={1.5}>
      {error && <Alert severity="error">{error}</Alert>}
      <Paper variant="outlined" sx={{ p: 2 }}>
        <Stack direction={{ xs: 'column', md: 'row' }} spacing={1} alignItems={{ md: 'center' }} flexWrap="wrap" useFlexGap>
          <TextField select size="small" label={t('service')} value={form.itemId} onChange={(e) => setForm({ ...form, itemId: e.target.value })} sx={{ minWidth: 220 }}>
            {items.map((i) => (
              <MenuItem key={i.id} value={i.id}>
                {i.name}
              </MenuItem>
            ))}
          </TextField>
          <TextField size="small" type="number" label={t('duration')} value={form.duration} onChange={(e) => setForm({ ...form, duration: Number(e.target.value) || 0 })} sx={{ width: { md: 130 } }} />
          <TextField size="small" type="number" label={t('buffer')} value={form.buffer} onChange={(e) => setForm({ ...form, buffer: Number(e.target.value) || 0 })} sx={{ width: { md: 130 } }} />
          <TextField size="small" type="number" label={t('depositPercent')} value={form.deposit} onChange={(e) => setForm({ ...form, deposit: Number(e.target.value) || 0 })} sx={{ width: { md: 130 } }} />
          <FormControlLabel control={<Switch checked={form.online} onChange={(e) => setForm({ ...form, online: e.target.checked })} />} label={t('onlineBooking')} />
          <FormControlLabel control={<Switch checked={form.atHome} onChange={(e) => setForm({ ...form, atHome: e.target.checked })} />} label={t('atHome')} />
          {resources.some((r) => r.isActive) && (
            <TextField
              select
              size="small"
              label={t('serviceResources')}
              value={form.resourceIds}
              onChange={(e) => setForm({ ...form, resourceIds: e.target.value as unknown as string[] })}
              slotProps={{ select: { multiple: true, renderValue: (v) => (v as string[]).map(resourceName).join(', ') } }}
              sx={{ minWidth: 200 }}
            >
              {resources.filter((r) => r.isActive).map((r) => (
                <MenuItem key={r.id} value={r.id}>
                  {r.name}
                </MenuItem>
              ))}
            </TextField>
          )}
          {form.atHome && <TextField size="small" type="number" label={t('travelMinutes')} value={form.travel} onChange={(e) => setForm({ ...form, travel: Number(e.target.value) || 0 })} sx={{ width: 150 }} />}
          <Button variant="contained" disabled={!form.itemId} onClick={() => void save()}>
            {t('addService')}
          </Button>
        </Stack>
      </Paper>
      {services.map((s) => (
        <Paper key={s.id} variant="outlined" sx={{ p: 1.5 }}>
          <Typography fontWeight={700}>
            {s.name} · {formatMoney(s.price)}
          </Typography>
          <Typography variant="body2" color="text.secondary">
            {s.durationMinutes} min + {s.bufferMinutes} min · {t('depositPercent')}: {s.depositPercent}% · {s.onlineBooking ? t('onlineBooking') : '—'}
            {s.atHome ? ` · ${t('atHomeLine', { minutes: s.travelMinutes })}` : ''}
            {s.resourceIds.length > 0 ? ` · ${t('resourcesLine', { names: s.resourceIds.map(resourceName).join(', ') })}` : ''}
          </Typography>
          {s.variants.length > 0 && <VariantDurations service={s} t={t} onSaved={() => void query.refetch()} />}
        </Paper>
      ))}
    </Stack>
  );
}

/** Salas e equipamentos (F9-BE-01): uso exclusivo, um atendimento por vez. */
export function ResourcesPanel() {
  const t = useTranslations('agenda');
  const query = useListSchedulingResources();
  const resources = okData(query.data) ?? [];
  const [name, setName] = useState('');
  const [kind, setKind] = useState('Room');
  const [error, setError] = useState<string | null>(null);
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
    <Stack spacing={1.5}>
      <Alert severity="info">{t('resourcesHint')}</Alert>
      {error && <Alert severity="error">{error}</Alert>}
      <Paper variant="outlined" sx={{ p: 2 }}>
        <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1}>
          <TextField size="small" label={t('resourceName')} value={name} onChange={(e) => setName(e.target.value)} sx={{ flex: 1, minWidth: 200 }} />
          <TextField select size="small" label={t('resourceKind')} value={kind} onChange={(e) => setKind(e.target.value)} sx={{ width: { sm: 180 }, flexShrink: 0 }}>
            {['Room', 'Equipment'].map((k) => (
              <MenuItem key={k} value={k}>
                {t(`kind${k as 'Room'}`)}
              </MenuItem>
            ))}
          </TextField>
          <Button
            variant="contained"
            disabled={!name.trim()}
            onClick={() =>
              void run(async () => {
                await createSchedulingResource({ id: null, name, kind, isActive: true });
                setName('');
              })
            }
          >
            {t('addResource')}
          </Button>
        </Stack>
      </Paper>
      {resources.length === 0 && <EmptyState title={t('resourcesEmpty')} />}
      {resources.map((r) => (
        <Paper key={r.id} variant="outlined" sx={{ p: 1.5, display: 'flex', alignItems: 'center', gap: 1 }}>
          <Box sx={{ flex: 1 }}>
            <Typography fontWeight={600}>{r.name}</Typography>
            <Typography variant="body2" color="text.secondary">
              {t(`kind${r.kind as 'Room'}`)}
            </Typography>
          </Box>
          <FormControlLabel
            control={<Switch checked={r.isActive} onChange={(e) => void run(() => updateSchedulingResource(r.id, { id: r.id, name: r.name, kind: r.kind, isActive: e.target.checked }))} />}
            label={t('resourceActive')}
          />
        </Paper>
      ))}
    </Stack>
  );
}

/** Pacotes de sessões (CA-SCH-04). */
export function PackagesPanel() {
  const t = useTranslations('agenda');
  const query = useListServicePackages();
  const packages = okData(query.data) ?? [];
  const services = okData(useListBookableServices().data) ?? [];
  const [form, setForm] = useState({ name: '', customer: '', phone: '', serviceItemId: '', total: 10, used: 0 });
  const [error, setError] = useState<string | null>(null);
  const create = async () => {
    try {
      await createServicePackage({ customerName: form.customer, customerPhone: form.phone, serviceItemId: form.serviceItemId, name: form.name, total: form.total, used: form.used, expiresOn: null });
      setError(null);
      void query.refetch();
    } catch (e) {
      setError(apiMessage(e, t('error')));
    }
  };
  return (
    <Stack spacing={1.5}>
      {error && <Alert severity="error">{error}</Alert>}
      <Paper variant="outlined" sx={{ p: 2 }}>
        <Stack direction={{ xs: 'column', md: 'row' }} spacing={1}>
          <TextField size="small" label={t('customer')} value={form.customer} onChange={(e) => setForm({ ...form, customer: e.target.value })} />
          <PhoneField size="small" label={t('phone')} value={form.phone} onChange={(v) => setForm({ ...form, phone: v })} />
          <TextField select size="small" label={t('service')} value={form.serviceItemId} onChange={(e) => setForm({ ...form, serviceItemId: e.target.value })} sx={{ minWidth: 180 }}>
            {services.map((s) => (
              <MenuItem key={s.itemId} value={s.itemId}>
                {s.name}
              </MenuItem>
            ))}
          </TextField>
          <TextField size="small" label={t('packageName')} value={form.name} onChange={(e) => setForm({ ...form, name: e.target.value })} />
          <TextField size="small" type="number" label={t('sessions')} value={form.total} onChange={(e) => setForm({ ...form, total: Number(e.target.value) || 1 })} sx={{ width: 100 }} />
          <TextField size="small" type="number" label={t('used')} value={form.used} onChange={(e) => setForm({ ...form, used: Number(e.target.value) || 0 })} sx={{ width: 100 }} />
          <Button variant="contained" disabled={!form.customer || !form.phone || !form.serviceItemId || !form.name} onClick={() => void create()}>
            {t('newPackage')}
          </Button>
        </Stack>
      </Paper>
      {packages.map((p) => (
        <Paper key={p.id} variant="outlined" sx={{ p: 1.5, display: 'flex', justifyContent: 'space-between' }}>
          <Typography>
            {p.customerName} · {p.name}
          </Typography>
          <Typography fontWeight={700}>{t('remaining', { count: p.remaining })}</Typography>
        </Paper>
      ))}
    </Stack>
  );
}

/** Lista de espera (F9-BE-06): avisada por WhatsApp quando um horário do dia abre. */
export function WaitlistPanel() {
  const t = useTranslations('agenda');
  const [day, setDay] = useState('');
  const query = useListWaitlist(day ? { date: day } : undefined);
  const entries = okData(query.data) ?? [];
  const services = okData(useListBookableServices().data) ?? [];
  const professionals = okData(useListProfessionals().data) ?? [];
  const [form, setForm] = useState({ customer: '', phone: '', serviceItemId: '', professionalId: '', date: localDate(new Date()) });
  const [error, setError] = useState<string | null>(null);
  const run = async (fn: () => Promise<unknown>) => {
    try {
      await fn();
      setError(null);
      void query.refetch();
    } catch (e) {
      setError(apiMessage(e, t('error')));
    }
  };
  const serviceName = (id: string) => services.find((s) => s.itemId === id)?.name ?? '';
  return (
    <Stack spacing={1.5}>
      <Alert severity="info">{t('waitlistHint')}</Alert>
      {error && <Alert severity="error">{error}</Alert>}
      <Paper variant="outlined" sx={{ p: 2 }}>
        <Stack direction={{ xs: 'column', md: 'row' }} spacing={1} flexWrap="wrap" useFlexGap>
          <TextField size="small" label={t('customer')} value={form.customer} onChange={(e) => setForm({ ...form, customer: e.target.value })} />
          <PhoneField size="small" label={t('phone')} value={form.phone} onChange={(v) => setForm({ ...form, phone: v })} />
          <TextField select size="small" label={t('service')} value={form.serviceItemId} onChange={(e) => setForm({ ...form, serviceItemId: e.target.value })} sx={{ minWidth: 180 }}>
            {services.map((s) => (
              <MenuItem key={s.itemId} value={s.itemId}>
                {s.name}
              </MenuItem>
            ))}
          </TextField>
          <TextField select size="small" label={t('professional')} value={form.professionalId} onChange={(e) => setForm({ ...form, professionalId: e.target.value })} sx={{ minWidth: 160, flex: 1 }} slotProps={{ select: { displayEmpty: true }, inputLabel: { shrink: true } }}>
            <MenuItem value="">{t('anyProfessional')}</MenuItem>
            {professionals.map((p) => (
              <MenuItem key={p.id} value={p.id}>
                {p.name}
              </MenuItem>
            ))}
          </TextField>
          <DateField label={t('date')} value={form.date} onChange={(v) => setForm({ ...form, date: v })} size="small" />
          <Button
            variant="contained"
            sx={{ whiteSpace: 'nowrap' }}
            disabled={!form.customer || !form.phone || !form.serviceItemId || !form.date}
            onClick={() => void run(() => addToWaitlist({ customerName: form.customer, customerPhone: form.phone, serviceItemId: form.serviceItemId, professionalId: form.professionalId || null, date: form.date }))}
          >
            {t('waitlistAdd')}
          </Button>
        </Stack>
      </Paper>
      <Stack direction="row" spacing={1} alignItems="center">
        <DateField label={t('date')} value={day} onChange={setDay} size="small" />
        {day && <Button onClick={() => setDay('')}>{t('waitlistAllDays')}</Button>}
      </Stack>
      {entries.length === 0 && <EmptyState title={t('waitlistEmpty')} />}
      {entries.map((e) => (
        <Paper key={e.id} variant="outlined" sx={{ p: 1.5, display: 'flex', alignItems: 'center', gap: 1, flexWrap: 'wrap' }}>
          <Box sx={{ flex: 1, minWidth: 200 }}>
            <Typography fontWeight={600}>
              {e.customerName} · {e.customerPhone}
            </Typography>
            <Typography variant="body2" color="text.secondary">
              {formatDate(`${e.date}T12:00:00`)} · {serviceName(e.serviceItemId)}
              {e.professionalId ? ` · ${professionals.find((p) => p.id === e.professionalId)?.name ?? ''}` : ''}
            </Typography>
          </Box>
          <StatusChip label={t(e.status === 'Notified' ? 'waitlistStatusNotified' : 'waitlistStatusWaiting')} tone={e.status === 'Notified' ? 'success' : 'warning'} />
          <IconButton aria-label={t('waitlistRemove')} onClick={() => void run(() => removeFromWaitlist(e.id))}>
            <DeleteOutlineIcon />
          </IconButton>
        </Paper>
      ))}
    </Stack>
  );
}

/** Extrato de comissões por período (CA-SCH-06). */
export function CommissionsPanel() {
  const t = useTranslations('agenda');
  const professionals = okData(useListProfessionals().data) ?? [];
  const [professionalId, setProfessionalId] = useState('');
  const [from, setFrom] = useState(shiftDate(localDate(new Date()), -30));
  const [to, setTo] = useState(localDate(new Date()));
  const statementQuery = useGetCommissionStatement({ professionalId: professionalId || undefined, from, to });
  const statement = okData(statementQuery.data);
  const closingsQuery = useListCommissionClosings({ professionalId: professionalId || undefined });
  const closings = okData(closingsQuery.data) ?? [];
  const [message, setMessage] = useState<{ ok: boolean; text: string } | null>(null);
  const openEntries = (statement?.entries ?? []).filter((e) => !e.closingId);
  const openTotal = openEntries.reduce((sum, e) => sum + e.amount, 0);
  const close = async () => {
    try {
      const c = okData(await closeCommissions({ professionalId, from, to, dueDate: null }));
      setMessage({ ok: true, text: t('closingDone', { total: formatMoney(c?.total ?? 0) }) });
      void statementQuery.refetch();
      void closingsQuery.refetch();
    } catch (e) {
      setMessage({ ok: false, text: apiMessage(e, t('error')) });
    }
  };
  return (
    <Stack spacing={1.5}>
      <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1}>
        <TextField select size="small" label={t('professional')} value={professionalId} onChange={(e) => setProfessionalId(e.target.value)} sx={{ minWidth: 200 }} slotProps={{ select: { displayEmpty: true }, inputLabel: { shrink: true } }}>
          <MenuItem value="">{t('anyProfessional')}</MenuItem>
          {professionals.map((p) => (
            <MenuItem key={p.id} value={p.id}>
              {p.name}
            </MenuItem>
          ))}
        </TextField>
        <DateField label={t('from')} value={from} onChange={setFrom} size="small" />
        <DateField label={t('to')} value={to} onChange={setTo} size="small" />
      </Stack>
      {message && (
        <Alert severity={message.ok ? 'success' : 'error'} onClose={() => setMessage(null)}>
          {message.text}
        </Alert>
      )}
      <Stack direction="row" spacing={2} alignItems="center" flexWrap="wrap" useFlexGap>
        <Typography variant="h6">
          {t('total')}: {formatMoney(statement?.total ?? 0)}
        </Typography>
        {professionalId && openEntries.length > 0 && (
          <Button variant="contained" onClick={() => void close()}>
            {t('closePeriod', { total: formatMoney(openTotal) })}
          </Button>
        )}
      </Stack>
      {!professionalId && <Typography variant="body2" color="text.secondary">{t('closeHint')}</Typography>}
      {(statement?.entries ?? []).map((e) => (
        <Paper key={e.id} variant="outlined" sx={{ p: 1.5, display: 'flex', justifyContent: 'space-between' }}>
          <Typography>
            {e.description} · {t('commissionLine', { percent: e.percent, base: formatMoney(e.baseAmount) })}
          </Typography>
          <Stack direction="row" spacing={1} alignItems="center">
            {e.closingId && <Chip size="small" label={t('closed')} />}
            <Typography fontWeight={700}>{formatMoney(e.amount)}</Typography>
          </Stack>
        </Paper>
      ))}
      {closings.length > 0 && (
        <>
          <Typography variant="subtitle2" sx={{ pt: 1 }}>
            {t('closings')}
          </Typography>
          {closings.map((c) => (
            <Paper key={c.id} variant="outlined" sx={{ p: 1.5, display: 'flex', justifyContent: 'space-between', gap: 1, flexWrap: 'wrap' }}>
              <Typography>
                {c.professionalName} · {formatDate(`${c.from}T12:00:00`).slice(0, 5)}–{formatDate(`${c.to}T12:00:00`).slice(0, 5)} · {t('closingDue', { date: formatDate(`${c.dueDate}T12:00:00`) })}
              </Typography>
              <Typography fontWeight={700}>{formatMoney(c.total)}</Typography>
            </Paper>
          ))}
        </>
      )}
    </Stack>
  );
}

/** Antecedência, janela, prazo do sinal, cancelamento e faltas. */
export function SchedulingSettingsPanel({ bookingUrl }: { bookingUrl: string | null }) {
  const t = useTranslations('agenda');
  const settings = okData(useGetSchedulingSettings().data);
  const [form, setForm] = useState(settings);
  const [message, setMessage] = useState<{ ok: boolean; text: string } | null>(null);
  useEffect(() => setForm(settings), [settings]);
  if (!form) return <LoadingSkeleton />;
  const field = (key: keyof typeof form, label: string) => <TextField type="number" label={label} value={form[key]} onChange={(e) => setForm({ ...form, [key]: Number(e.target.value) || 0 })} />;
  return (
    <Stack spacing={2} sx={{ maxWidth: 480 }}>
      {bookingUrl && <Alert severity="info">{t('bookingLink', { url: bookingUrl })}</Alert>}
      {message && <Alert severity={message.ok ? 'success' : 'error'}>{message.text}</Alert>}
      {field('slotStepMinutes', t('slotStep'))}
      {field('minAdvanceMinutes', t('minAdvance'))}
      {field('maxDays', t('maxDays'))}
      {field('pendingMinutes', t('pendingMinutes'))}
      {field('cancelHours', t('cancelHours'))}
      {field('noShowLimit', t('noShowLimit'))}
      <Box>
        <Button variant="contained" onClick={() => void updateSchedulingSettings(form).then(() => setMessage({ ok: true, text: t('saved') })).catch((e: unknown) => setMessage({ ok: false, text: apiMessage(e, t('error')) }))}>
          {t('save')}
        </Button>
      </Box>
    </Stack>
  );
}
