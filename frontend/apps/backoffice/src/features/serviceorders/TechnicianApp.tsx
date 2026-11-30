'use client';

import ChevronLeftIcon from '@mui/icons-material/ChevronLeft';
import ChevronRightIcon from '@mui/icons-material/ChevronRight';
import CloudOffIcon from '@mui/icons-material/CloudOff';
import Alert from '@mui/material/Alert';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import IconButton from '@mui/material/IconButton';
import Paper from '@mui/material/Paper';
import Stack from '@mui/material/Stack';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import {
  getMyServiceOrderReport,
  okData,
  openBlob,
  orbeFetch,
  uploadFile,
  useGetMyServiceAgenda,
  useGetMyServiceOrder,
  useListMyChecklistTemplates,
  type ChecklistTemplateDto,
  type ServiceVisitDto,
} from '@orbe/api-client';
import { DateField, EmptyState, ResponsiveDialog, SignaturePad, StatusChip, useOnlineStatus } from '@orbe/ui';
import { formatDate, formatMoney, formatTime } from '@orbe/utils';
import { useTranslations } from 'next-intl';
import { useCallback, useEffect, useMemo, useState } from 'react';
import { ChecklistDialog } from './ChecklistDialog';
import { flushQueue, indexedDbStore, memoryStore, queueRequest, queueUpload, type QueueStore, type QueueTransport } from './offlineQueue';
import { STATUS_TONE } from './serviceOrders';

type T = ReturnType<typeof useTranslations<'serviceOrders'>>;

const API = '/api/v1/service-orders/me';
const VISIT_TONE: Record<string, 'neutral' | 'info' | 'success' | 'danger'> = { Scheduled: 'neutral', InProgress: 'info', Done: 'success', Canceled: 'danger' };

const localDay = (d: Date) => new Date(d.getTime() - d.getTimezoneOffset() * 60000).toISOString().slice(0, 10);
const shift = (day: string, n: number) => localDay(new Date(new Date(`${day}T12:00:00`).getTime() + n * 86400000));

/** Envio real da fila: arquivos como "service_order_photo" e requisições com a chave de idempotência da ação. */
const transport: QueueTransport = {
  upload: async (blob, name) => {
    const r = okData(await uploadFile({ file: new File([blob], name, { type: blob.type || 'image/png' }) }, { purpose: 'service_order_photo' }));
    if (!r) throw new Error('upload');
    return r.id;
  },
  send: async (method, url, body, key) => {
    await orbeFetch(url, { method, body: JSON.stringify(body), headers: { 'Content-Type': 'application/json', 'Idempotency-Key': key } });
  },
};

/** Posição atual (quando o técnico permite); sem permissão o check-in vale sem coordenadas. */
const position = () =>
  new Promise<{ latitude: number | null; longitude: number | null }>((resolve) => {
    if (typeof navigator === 'undefined' || !navigator.geolocation) return resolve({ latitude: null, longitude: null });
    navigator.geolocation.getCurrentPosition(
      (p) => resolve({ latitude: Math.round(p.coords.latitude * 1e6) / 1e6, longitude: Math.round(p.coords.longitude * 1e6) / 1e6 }),
      () => resolve({ latitude: null, longitude: null }),
      { enableHighAccuracy: true, timeout: 8000, maximumAge: 60000 },
    );
  });

/** App do técnico (F10-FE-06): agenda do dia, check-in/out com localização, checklist, peças e etapas — offline-first. */
export function TechnicianApp() {
  const t = useTranslations('serviceOrders');
  const online = useOnlineStatus();
  const store = useMemo<QueueStore>(() => (typeof indexedDB !== 'undefined' ? indexedDbStore() : memoryStore()), []);
  const [day, setDay] = useState(localDay(new Date()));
  const from = new Date(`${day}T00:00:00`).toISOString();
  const to = new Date(`${day}T23:59:59`).toISOString();
  const agendaQuery = useGetMyServiceAgenda({ from, to });
  const agenda = okData(agendaQuery.data);
  const [pending, setPending] = useState(0);
  const [syncError, setSyncError] = useState<string | null>(null);
  const [info, setInfo] = useState<string | null>(null);
  const [openOrder, setOpenOrder] = useState<string | null>(null);
  const [checkingOut, setCheckingOut] = useState<ServiceVisitDto | null>(null);

  const refreshPending = useCallback(async () => setPending((await store.all()).length), [store]);

  const sync = useCallback(async () => {
    if (!navigator.onLine) return;
    const r = await flushQueue(store, transport);
    setSyncError(r.error ?? null);
    await refreshPending();
    if (r.sent > 0) {
      setInfo(null);
      void agendaQuery.refetch();
    }
  }, [store, refreshPending, agendaQuery]);

  useEffect(() => {
    void refreshPending();
    if (online) void sync();
  }, [online, sync, refreshPending]);

  /** Toda ação passa pela fila: com internet sobe na hora; sem internet fica guardada. */
  const act = async (method: 'POST' | 'PUT', path: string, body: unknown, label: string) => {
    await queueRequest(store, method, `${API}${path}`, body, label);
    await refreshPending();
    if (navigator.onLine) await sync();
    else setInfo(t('queued'));
  };

  const checkIn = async (v: ServiceVisitDto) => act('POST', `/visits/${v.id}/check-in`, await position(), t('checkIn'));

  return (
    <Stack spacing={2}>
      {!online && (
        <Alert severity="warning" icon={<CloudOffIcon />}>
          {t('offline')}
        </Alert>
      )}
      {(pending > 0 || syncError) && (
        <Alert severity={syncError ? 'error' : 'info'} action={online && pending > 0 ? <Button color="inherit" size="small" onClick={() => void sync()}>{t('syncNow')}</Button> : undefined}>
          {t('pendingSync', { count: pending })}
          {syncError ? ` ${t('syncError', { error: syncError })}` : ''}
        </Alert>
      )}
      {info && (
        <Alert severity="success" onClose={() => setInfo(null)}>
          {info}
        </Alert>
      )}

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

      {agenda && agenda.visits.length === 0 && <EmptyState title={t('myEmpty')} />}
      {agenda?.visits.map((v) => (
        <Paper key={v.id} variant="outlined" sx={{ p: 1.5 }}>
          <Stack spacing={0.75}>
            <Stack direction="row" spacing={1} sx={{ alignItems: 'center' }}>
              <Typography fontWeight={700}>
                {formatTime(v.startAt)}–{formatTime(v.endAt)}
              </Typography>
              <Typography sx={{ flex: 1 }} noWrap>
                {t('number', { number: v.orderNumber })} · {v.customerName}
              </Typography>
              <StatusChip label={t(`visitStatus_${v.status as 'Scheduled'}`)} tone={VISIT_TONE[v.status] ?? 'neutral'} />
            </Stack>
            {v.assetLabel && <Typography variant="body2" color="text.secondary">{v.assetLabel}</Typography>}
            {v.address && (
              <Typography variant="body2">
                {v.address}{' '}
                <Button size="small" href={`https://www.google.com/maps/search/?api=1&query=${encodeURIComponent(v.address)}`} target="_blank" rel="noreferrer">
                  {t('openMap')}
                </Button>
              </Typography>
            )}
            {v.checkInAt && <Typography variant="body2" color="text.secondary">{t('checkedInAt', { time: formatTime(v.checkInAt) })}{v.checkOutAt ? ` · ${t('checkedOutAt', { time: formatTime(v.checkOutAt) })}` : ''}</Typography>}
            <Stack direction="row" spacing={1} useFlexGap sx={{ flexWrap: 'wrap' }}>
              {v.status === 'Scheduled' && <Button variant="contained" onClick={() => void checkIn(v)}>{t('checkIn')}</Button>}
              {v.status === 'InProgress' && <Button variant="contained" color="success" onClick={() => setCheckingOut(v)}>{t('checkOut')}</Button>}
              <Button onClick={() => setOpenOrder(v.orderId)}>{t('details')}</Button>
            </Stack>
          </Stack>
        </Paper>
      ))}

      {agenda && agenda.orders.length > 0 && (
        <>
          <Typography variant="subtitle1" fontWeight={700}>
            {t('myOrders')}
          </Typography>
          {agenda.orders.map((o) => (
            <Paper key={o.id} variant="outlined" onClick={() => setOpenOrder(o.id)} sx={{ p: 1.25, display: 'flex', gap: 1, alignItems: 'center', cursor: 'pointer' }}>
              <Typography fontWeight={700}>{t('number', { number: o.number })}</Typography>
              <Typography sx={{ flex: 1 }} noWrap>
                {o.customerName}
                {o.assetLabel ? ` · ${o.assetLabel}` : ''}
              </Typography>
              <StatusChip label={t(`status_${o.status as 'Open'}`)} tone={STATUS_TONE[o.status] ?? 'neutral'} />
            </Paper>
          ))}
        </>
      )}

      {openOrder && <MyOrderDialog id={openOrder} t={t} store={store} act={act} onClose={() => { setOpenOrder(null); void agendaQuery.refetch(); }} />}
      {checkingOut && (
        <CheckOutDialog
          visit={checkingOut}
          t={t}
          onClose={() => setCheckingOut(null)}
          onDone={async (notes, signedBy, signature) => {
            const signatureId = signature ? await queueUpload(store, signature, 'assinatura.png') : null;
            await act('POST', `/visits/${checkingOut.id}/check-out`, { ...(await position()), notes, signedBy, signatureFileId: signatureId }, t('checkOut'));
            setCheckingOut(null);
          }}
        />
      )}
    </Stack>
  );
}

function MyOrderDialog({ id, t, store, act, onClose }: { id: string; t: T; store: QueueStore; act: (method: 'POST' | 'PUT', path: string, body: unknown, label: string) => Promise<void>; onClose: () => void }) {
  const query = useGetMyServiceOrder(id);
  const os = okData(query.data);
  const templates = (okData(useListMyChecklistTemplates().data) ?? []).filter((x) => x.isActive && os && (x.typeIds.length === 0 || x.typeIds.includes(os.typeId)));
  const [checklist, setChecklist] = useState<ChecklistTemplateDto | null>(null);
  const run = async (path: string, body: unknown, label: string) => {
    await act('POST', `/orders/${id}${path}`, body, label);
    void query.refetch();
  };
  if (!os) return null;
  const working = ['InProgress', 'WaitingParts'].includes(os.status);
  return (
    <ResponsiveDialog open title={`${t('number', { number: os.number })} · ${os.customerName}`} onClose={onClose}>
      <Stack spacing={1.5} sx={{ minWidth: { sm: 520 } }}>
        <StatusChip label={t(`status_${os.status as 'Open'}`)} tone={STATUS_TONE[os.status] ?? 'neutral'} />
        {os.assetLabel && <Typography color="text.secondary">{os.assetLabel}</Typography>}
        <Typography sx={{ whiteSpace: 'pre-wrap' }}>{os.report}</Typography>
        {os.diagnosis && <Typography variant="body2">{os.diagnosis}</Typography>}

        {os.items.filter((i) => i.status === 'Approved').map((i) => (
          <Stack key={i.id} direction="row" spacing={1} sx={{ alignItems: 'center' }}>
            <Typography sx={{ flex: 1 }} noWrap>
              {i.quantity} × {i.description}
            </Typography>
            {i.applied ? <StatusChip label={t('applied')} tone="success" /> : i.kind === 'Part' && working && <Button size="small" variant="outlined" onClick={() => void run(`/items/${i.id}/apply`, {}, t('usedPart'))}>{t('usedPart')}</Button>}
            <Typography variant="body2">{formatMoney(i.total)}</Typography>
          </Stack>
        ))}

        {templates.map((tpl) => {
          const done = os.checklists.find((c) => c.templateId === tpl.id);
          return (
            <Stack key={tpl.id} direction="row" spacing={1} sx={{ alignItems: 'center' }}>
              <StatusChip label={t(`stage_${tpl.stage as 'Entry'}`)} tone={tpl.stage === 'Entry' ? 'info' : 'success'} />
              <Typography sx={{ flex: 1 }}>{tpl.name}</Typography>
              {done && <Typography variant="body2" color="text.secondary">{formatDate(done.completedAt).slice(0, 5)}</Typography>}
              <Button size="small" onClick={() => setChecklist(tpl)}>{done ? t('edit') : t('fill')}</Button>
            </Stack>
          );
        })}

        <Stack direction="row" spacing={1} useFlexGap sx={{ flexWrap: 'wrap' }}>
          {(['Approved', 'WaitingParts'].includes(os.status) || (!os.requiresApproval && ['Open', 'Diagnosing'].includes(os.status))) && (
            <Button variant="contained" onClick={() => void run('/stage', { status: 'InProgress' }, t('startWork'))}>{os.status === 'WaitingParts' ? t('resume') : t('startWork')}</Button>
          )}
          {os.status === 'InProgress' && <Button onClick={() => void run('/stage', { status: 'WaitingParts' }, t('waitParts'))}>{t('waitParts')}</Button>}
          {os.status === 'InProgress' && <Button variant="contained" color="success" onClick={() => void run('/stage', { status: 'Completed' }, t('complete'))}>{t('complete')}</Button>}
          {['Open', 'Diagnosing', 'Approved', 'InProgress'].includes(os.status) && (
            <>
              <Button onClick={() => void run('/timer/start', {}, t('startTimer'))}>{t('startTimer')}</Button>
              <Button onClick={() => void run('/timer/stop', {}, t('stopTimer'))}>{t('stopTimer')}</Button>
            </>
          )}
          <Button
            onClick={async () => {
              const r = okData(await getMyServiceOrderReport(os.id));
              if (r instanceof Blob) openBlob(r, `relatorio-os-${os.number}.pdf`);
            }}
          >
            {t('reportPdf')}
          </Button>
        </Stack>
        <Typography variant="body2" color="text.secondary">
          {t('worked', { minutes: os.workedMinutes })}
        </Typography>
      </Stack>
      {checklist && (
        <ChecklistDialog
          os={os}
          template={checklist}
          t={t}
          onClose={() => setChecklist(null)}
          onSaved={() => { setChecklist(null); void query.refetch(); }}
          upload={async (blob, name) => ({ id: await queueUpload(store, blob, name), url: URL.createObjectURL(blob) })}
          submit={(answers, signedBy) => act('PUT', `/orders/${os.id}/checklists/${checklist.id}`, { answers, signedBy }, checklist.name)}
        />
      )}
    </ResponsiveDialog>
  );
}

function CheckOutDialog({ visit, t, onClose, onDone }: { visit: ServiceVisitDto; t: T; onClose: () => void; onDone: (notes: string, signedBy: string, signature: Blob | null) => Promise<void> }) {
  const [notes, setNotes] = useState('');
  const [signedBy, setSignedBy] = useState(visit.customerName);
  const [signature, setSignature] = useState<Blob | null>(null);
  const [busy, setBusy] = useState(false);
  return (
    <ResponsiveDialog
      open
      title={t('checkOut')}
      onClose={onClose}
      actions={
        <Button variant="contained" color="success" disabled={busy || !notes.trim()} onClick={async () => { setBusy(true); await onDone(notes, signedBy, signature); setBusy(false); }}>
          {t('checkOut')}
        </Button>
      }
    >
      <Stack spacing={1.5} sx={{ minWidth: { sm: 460 } }}>
        <TextField label={t('technicianNotes')} value={notes} onChange={(e) => setNotes(e.target.value)} multiline minRows={3} slotProps={{ htmlInput: { maxLength: 2000 } }} />
        <SignaturePad label={t('customerSignature')} clearLabel={t('clearSignature')} onChange={setSignature} />
        <TextField size="small" label={t('signedBy')} value={signedBy} onChange={(e) => setSignedBy(e.target.value)} />
      </Stack>
    </ResponsiveDialog>
  );
}
