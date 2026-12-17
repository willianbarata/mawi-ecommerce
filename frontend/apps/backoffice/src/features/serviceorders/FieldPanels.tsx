'use client';

import AddIcon from '@mui/icons-material/Add';
import ChevronLeftIcon from '@mui/icons-material/ChevronLeft';
import ChevronRightIcon from '@mui/icons-material/ChevronRight';
import Alert from '@mui/material/Alert';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import IconButton from '@mui/material/IconButton';
import MenuItem from '@mui/material/MenuItem';
import Paper from '@mui/material/Paper';
import Stack from '@mui/material/Stack';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import {
  cancelServiceVisit,
  getServiceOrderPdf,
  okData,
  openBlob,
  scheduleServiceVisit,
  sendServiceOrderProof,
  uploadFile,
  useGetMeContext,
  useGetServiceOrdersReport,
  useListMembers,
  useListServiceVisits,
  type ServiceOrderDto,
  type ServiceVisitDto,
} from '@mawi/api-client';
import { DateField, EmptyState, ResponsiveDialog, StatCard, StatusChip } from '@mawi/ui';
import { formatDate, formatMoney, formatTime } from '@mawi/utils';
import { useTranslations } from 'next-intl';
import { useRouter } from 'next/navigation';
import { useState } from 'react';
import { apiMessage } from '@/features/storefront/store';
import { can } from '@/lib/permissions';
import { publicLink } from './serviceOrders';

type T = ReturnType<typeof useTranslations<'serviceOrders'>>;

const VISIT_TONE: Record<string, 'neutral' | 'info' | 'success' | 'danger'> = { Scheduled: 'neutral', InProgress: 'info', Done: 'success', Canceled: 'danger' };
const PROOF_TONE: Record<string, 'warning' | 'success' | 'danger'> = { Pending: 'warning', Approved: 'success', Rejected: 'danger' };
const localDay = (d: Date) => new Date(d.getTime() - d.getTimezoneOffset() * 60000).toISOString().slice(0, 10);
const shift = (day: string, n: number) => localDay(new Date(new Date(`${day}T12:00:00`).getTime() + n * 86400000));

/** Nomes dos técnicos (membros da equipe), quando quem vê pode listar a equipe. */
function useMemberNames() {
  const context = okData(useGetMeContext().data);
  const allowed = can(context?.permissions ?? [], 'identity.users.read');
  const members = okData(useListMembers({ query: { enabled: allowed } }).data) ?? [];
  return { members, name: (userId: string) => members.find((m) => m.userId === userId)?.name };
}

const mapLink = (lat?: number | null, lng?: number | null) => (lat != null && lng != null ? `https://www.google.com/maps/search/?api=1&query=${lat},${lng}` : null);

function VisitLine({ v, t, name, onCancel, onOpen }: { v: ServiceVisitDto; t: T; name?: string; onCancel?: () => void; onOpen?: () => void }) {
  const checkIn = mapLink(v.checkInLatitude, v.checkInLongitude);
  return (
    <Paper variant="outlined" sx={{ p: 1.25, display: 'flex', gap: 1.5, alignItems: 'center', flexWrap: 'wrap' }}>
      <Typography fontWeight={700} sx={{ width: 112 }}>
        {formatTime(v.startAt)}–{formatTime(v.endAt)}
      </Typography>
      <Box sx={{ flex: 1, minWidth: 200, cursor: onOpen ? 'pointer' : undefined }} onClick={onOpen}>
        <Typography noWrap>
          {t('number', { number: v.orderNumber })} · {v.customerName}
        </Typography>
        <Typography variant="body2" color="text.secondary" noWrap>
          {[name ?? t('unknownTech'), v.address].filter(Boolean).join(' · ')}
        </Typography>
      </Box>
      {v.checkInAt && (
        <Typography variant="body2">
          {t('checkedInAt', { time: formatTime(v.checkInAt) })}
          {v.checkOutAt ? ` · ${t('checkedOutAt', { time: formatTime(v.checkOutAt) })}` : ''}
        </Typography>
      )}
      {checkIn && (
        <Button size="small" href={checkIn} target="_blank" rel="noreferrer">
          {t('location')}
        </Button>
      )}
      <StatusChip label={t(`visitStatus_${v.status as 'Scheduled'}`)} tone={VISIT_TONE[v.status] ?? 'neutral'} />
      {onCancel && v.status === 'Scheduled' && (
        <Button size="small" color="error" onClick={onCancel}>
          {t('cancelVisit')}
        </Button>
      )}
    </Paper>
  );
}

/** Agenda de visitas (F10-FE-07): dia a dia, com técnico, endereço e check-in/out registrados. */
export function VisitsPanel() {
  const t = useTranslations('serviceOrders');
  const router = useRouter();
  const [day, setDay] = useState(localDay(new Date()));
  const query = useListServiceVisits({ from: new Date(`${day}T00:00:00`).toISOString(), to: new Date(`${day}T23:59:59`).toISOString() });
  const visits = okData(query.data) ?? [];
  const { name } = useMemberNames();
  return (
    <Stack spacing={1.5}>
      <Stack direction="row" spacing={1} sx={{ alignItems: 'center' }}>
        <IconButton aria-label={t('back')} onClick={() => setDay(shift(day, -1))}>
          <ChevronLeftIcon />
        </IconButton>
        <Box sx={{ width: 170 }}>
          <DateField label={t('day')} value={day} onChange={setDay} size="small" />
        </Box>
        <IconButton aria-label={t('visitStart')} onClick={() => setDay(shift(day, 1))}>
          <ChevronRightIcon />
        </IconButton>
      </Stack>
      {visits.length === 0 && <EmptyState title={t('noVisits')} />}
      {visits.map((v) => (
        <VisitLine key={v.id} v={v} t={t} name={name(v.technicianUserId)} onOpen={() => router.push(`/ordens-servico/${v.orderId}`)} onCancel={() => void cancelServiceVisit(v.id).then(() => query.refetch())} />
      ))}
    </Stack>
  );
}

/** Relatórios da OS (F10-FE-07): volume, aprovação, tempo médio, garantia e produção por técnico. */
export function ReportsPanel() {
  const t = useTranslations('serviceOrders');
  const today = localDay(new Date());
  const [from, setFrom] = useState(shift(today, -30));
  const [to, setTo] = useState(today);
  const report = okData(useGetServiceOrdersReport({ from, to }).data);
  const { name } = useMemberNames();
  return (
    <Stack spacing={2}>
      <Stack direction="row" spacing={1.5}>
        <Box sx={{ width: 170 }}>
          <DateField label={t('startDate')} value={from} onChange={setFrom} size="small" />
        </Box>
        <Box sx={{ width: 170 }}>
          <DateField label={t('endDate')} value={to} onChange={setTo} size="small" />
        </Box>
      </Stack>
      {report && (
        <>
          <Box sx={{ display: 'grid', gap: 1.5, gridTemplateColumns: { xs: '1fr 1fr', md: 'repeat(4, 1fr)' } }}>
            <StatCard label={t('reportOpened')} value={String(report.opened)} />
            <StatCard label={t('reportCompleted')} value={String(report.completed)} />
            <StatCard label={t('reportDelivered')} value={String(report.delivered)} />
            <StatCard label={t('reportCanceled')} value={String(report.canceled)} />
            <StatCard label={t('reportApproval')} value={t('percent', { value: report.approvalRate })} />
            <StatCard label={t('reportAvgHours')} value={t('hours', { value: report.avgHoursToComplete })} />
            <StatCard label={t('reportWarranty')} value={t('percent', { value: report.warrantyRate })} />
            <StatCard label={t('reportRevenue')} value={formatMoney(report.revenue)} />
          </Box>
          <Typography variant="subtitle1" fontWeight={700}>
            {t('reportByTechnician')}
          </Typography>
          {report.byTechnician.map((x) => (
            <Paper key={x.userId} variant="outlined" sx={{ p: 1.25, display: 'flex', gap: 2, flexWrap: 'wrap' }}>
              <Typography fontWeight={600} sx={{ flex: 1, minWidth: 160 }}>
                {name(x.userId) ?? t('unknownTech')}
              </Typography>
              <Typography>
                {t('reportCompleted')}: {x.completed}
              </Typography>
              <Typography>{t('minutesShort', { value: x.workedMinutes })}</Typography>
              <Typography>{t('visitsDone', { count: x.visits })}</Typography>
            </Paper>
          ))}
        </>
      )}
    </Stack>
  );
}

/** Seções de campo e projeto no detalhe da OS: visitas, arte/prova e PDFs. */
export function FieldSections({ os, t, onChanged, onError, storeDomain }: { os: ServiceOrderDto; t: T; onChanged: () => void; onError: (m: string) => void; storeDomain?: string | null }) {
  const { members, name } = useMemberNames();
  const [scheduling, setScheduling] = useState(false);
  const [proofing, setProofing] = useState(false);
  const closed = ['Delivered', 'Closed', 'Canceled'].includes(os.status);
  const pdf = async (kind: 'receipt' | 'report') => {
    const r = okData(await getServiceOrderPdf(os.id, { kind }));
    if (r instanceof Blob) openBlob(r, `${kind === 'report' ? 'relatorio-tecnico' : 'comprovante'}-os-${os.number}.pdf`);
  };
  const copy = async (token: string) => {
    const link = publicLink(storeDomain, `/arte/${token}`);
    if (link) await navigator.clipboard?.writeText(link);
  };
  return (
    <>
      <Paper variant="outlined" sx={{ p: 2 }}>
        <Stack direction="row" spacing={1} sx={{ alignItems: 'center', mb: 1, flexWrap: 'wrap' }} useFlexGap>
          <Typography variant="subtitle1" fontWeight={700} sx={{ flex: 1 }}>
            {t('visits')}
          </Typography>
          {!closed && (
            <Button size="small" startIcon={<AddIcon />} onClick={() => setScheduling(true)}>
              {t('scheduleVisit')}
            </Button>
          )}
          <Button size="small" onClick={() => void pdf('receipt')}>
            {t('receiptPdf')}
          </Button>
          <Button size="small" onClick={() => void pdf('report')}>
            {t('reportPdf')}
          </Button>
        </Stack>
        <Stack spacing={0.75}>
          {os.visits.map((v) => (
            <Stack key={v.id} spacing={0.5}>
              <VisitLine v={{ ...v, startAt: v.startAt }} t={t} name={name(v.technicianUserId)} onCancel={() => void cancelServiceVisit(v.id).then(onChanged).catch((e) => onError(apiMessage(e, t('error'))))} />
              {v.notes && (
                <Typography variant="body2" sx={{ pl: 1 }}>
                  {v.notes}
                  {v.signedBy ? ` — ${v.signedBy}` : ''}
                </Typography>
              )}
            </Stack>
          ))}
        </Stack>
      </Paper>

      <Paper variant="outlined" sx={{ p: 2 }}>
        <Stack direction="row" spacing={1} sx={{ alignItems: 'center', mb: 1 }}>
          <Typography variant="subtitle1" fontWeight={700} sx={{ flex: 1 }}>
            {t('proofs')}
          </Typography>
          {!closed && (
            <Button size="small" startIcon={<AddIcon />} onClick={() => setProofing(true)}>
              {t('sendProof')}
            </Button>
          )}
        </Stack>
        <Stack spacing={0.75}>
          {os.proofs.map((p) => (
            <Stack key={p.id} direction="row" spacing={1} sx={{ alignItems: 'center', flexWrap: 'wrap' }} useFlexGap>
              <Typography fontWeight={600}>v{p.version}</Typography>
              {os.files[p.fileId]?.url && (
                <Button size="small" href={os.files[p.fileId]!.url!} target="_blank" rel="noreferrer">
                  {formatDate(p.sentAt).slice(0, 5)} {formatTime(p.sentAt)}
                </Button>
              )}
              <StatusChip label={t(`proofStatus_${p.status as 'Pending'}`)} tone={PROOF_TONE[p.status] ?? 'warning'} />
              {p.comment && p.decidedBy && <Typography variant="body2">{t('proofBy', { name: p.decidedBy, comment: p.comment })}</Typography>}
              {p.token && <Button size="small" onClick={() => void copy(p.token!)}>{t('copyProofLink')}</Button>}
            </Stack>
          ))}
        </Stack>
      </Paper>

      {scheduling && <ScheduleDialog os={os} t={t} members={members.map((m) => ({ id: m.userId, name: m.name }))} onClose={() => setScheduling(false)} onDone={() => { setScheduling(false); onChanged(); }} />}
      {proofing && <ProofDialog os={os} t={t} onClose={() => setProofing(false)} onDone={() => { setProofing(false); onChanged(); }} />}
    </>
  );
}

function ScheduleDialog({ os, t, members, onClose, onDone }: { os: ServiceOrderDto; t: T; members: { id: string; name: string }[]; onClose: () => void; onDone: () => void }) {
  const [form, setForm] = useState({ technicianUserId: os.technicianUserId ?? members[0]?.id ?? '', day: localDay(new Date(Date.now() + 86400000)), time: '09:00', duration: 120, address: os.serviceAddress ?? '' });
  const [error, setError] = useState<string | null>(null);
  const save = async () => {
    try {
      await scheduleServiceVisit(os.id, { technicianUserId: form.technicianUserId, startAt: new Date(`${form.day}T${form.time}:00`).toISOString(), durationMinutes: form.duration, address: form.address || null });
      onDone();
    } catch (e) {
      setError(apiMessage(e, t('error')));
    }
  };
  return (
    <ResponsiveDialog open title={t('scheduleVisit')} onClose={onClose} actions={<Button variant="contained" disabled={!form.technicianUserId} onClick={() => void save()}>{t('save')}</Button>}>
      <Stack spacing={1.5} sx={{ minWidth: { sm: 440 } }}>
        {error && <Alert severity="error">{error}</Alert>}
        <TextField select label={t('technicianPick')} value={form.technicianUserId} onChange={(e) => setForm({ ...form, technicianUserId: e.target.value })}>
          {members.map((m) => (
            <MenuItem key={m.id} value={m.id}>
              {m.name}
            </MenuItem>
          ))}
        </TextField>
        <Stack direction="row" spacing={1.5}>
          <Box sx={{ flex: 1 }}>
            <DateField label={t('visitStart')} value={form.day} onChange={(v) => setForm({ ...form, day: v })} />
          </Box>
          <TextField type="time" label={t('visitStart')} value={form.time} onChange={(e) => setForm({ ...form, time: e.target.value })} sx={{ width: 130, flexShrink: 0 }} slotProps={{ inputLabel: { shrink: true } }} />
          <TextField type="number" label={t('durationMinutes')} value={form.duration} onChange={(e) => setForm({ ...form, duration: Math.min(720, Math.max(15, Number(e.target.value) || 15)) })} sx={{ width: 130, flexShrink: 0 }} />
        </Stack>
        <TextField label={t('visitAddress')} value={form.address} onChange={(e) => setForm({ ...form, address: e.target.value })} />
      </Stack>
    </ResponsiveDialog>
  );
}

function ProofDialog({ os, t, onClose, onDone }: { os: ServiceOrderDto; t: T; onClose: () => void; onDone: () => void }) {
  const [file, setFile] = useState<File | null>(null);
  const [note, setNote] = useState('');
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const send = async () => {
    if (!file) return;
    setBusy(true);
    try {
      const uploaded = okData(await uploadFile({ file }, { purpose: 'attachment' }));
      if (uploaded) await sendServiceOrderProof(os.id, { fileId: uploaded.id, note: note || null });
      onDone();
    } catch (e) {
      setError(apiMessage(e, t('error')));
    } finally {
      setBusy(false);
    }
  };
  return (
    <ResponsiveDialog open title={t('sendProof')} onClose={onClose} actions={<Button variant="contained" disabled={!file || busy} onClick={() => void send()}>{t('sendProof')}</Button>}>
      <Stack spacing={1.5} sx={{ minWidth: { sm: 420 } }}>
        {error && <Alert severity="error">{error}</Alert>}
        <Button variant="outlined" component="label">
          {file?.name ?? t('proofFile')}
          <input hidden type="file" accept="image/*,application/pdf" onChange={(e) => setFile(e.target.files?.[0] ?? null)} />
        </Button>
        <TextField label={t('proofNote')} value={note} onChange={(e) => setNote(e.target.value)} multiline minRows={2} slotProps={{ htmlInput: { maxLength: 500 } }} />
      </Stack>
    </ResponsiveDialog>
  );
}
