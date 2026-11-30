'use client';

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
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import {
  addServiceOrderItem,
  applyServiceOrderPart,
  cancelServiceOrder,
  changeServiceOrderStage,
  closeServiceOrder,
  decideServiceOrderQuote,
  deliverServiceOrder,
  okData,
  removeServiceOrderItem,
  sendServiceOrderQuote,
  updateServiceOrder,
  useGetServiceOrder,
  useGetStorefrontAdmin,
  type ServiceOrderDto,
} from '@orbe/api-client';
import { DateField, ErrorState, LoadingSkeleton, MoneyField, PageHeader, ResponsiveDialog, StatusChip } from '@orbe/ui';
import { formatDate, formatMoney, formatPhone, formatTime } from '@orbe/utils';
import { useTranslations } from 'next-intl';
import { useRouter } from 'next/navigation';
import { useState } from 'react';
import { ItemPicker, type PickedItem } from '@/features/inventory/ItemPicker';
import { apiMessage } from '@/features/storefront/store';
import { PRIORITIES, proposedTotal, publicLink, STATUS_TONE } from './serviceOrders';

type T = ReturnType<typeof useTranslations<'serviceOrders'>>;

const ITEM_TONE: Record<string, 'neutral' | 'success' | 'danger'> = { Proposed: 'neutral', Approved: 'success', Rejected: 'danger' };
const EDITABLE = ['Open', 'Diagnosing', 'QuoteSent'];
const METHODS = ['Pix', 'Cash', 'CreditCard', 'DebitCard'] as const;

/** Detalhe da OS (F10-FE-03): resumo, itens/orçamento, ações da etapa, entrega e histórico. */
export function ServiceOrderDetail({ id }: { id: string }) {
  const t = useTranslations('serviceOrders');
  const router = useRouter();
  const query = useGetServiceOrder(id);
  const os = okData(query.data);
  const store = okData(useGetStorefrontAdmin().data);
  const [error, setError] = useState<string | null>(null);
  const [info, setInfo] = useState<string | null>(null);
  const [dialog, setDialog] = useState<'decision' | 'deliver' | 'cancel' | null>(null);

  if (query.isError) return <ErrorState />;
  if (!os) return <LoadingSkeleton />;

  const run = async (fn: () => Promise<unknown>) => {
    try {
      await fn();
      setError(null);
      await query.refetch();
    } catch (e) {
      setError(apiMessage(e, t('error')));
    }
  };
  const stage = (status: string) => run(() => changeServiceOrderStage(os.id, { status, note: null }));
  const copy = async (path: string) => {
    const link = publicLink(store?.primaryDomain, path);
    if (!link) return;
    await navigator.clipboard?.writeText(link);
    setInfo(t('copied'));
  };
  const editable = EDITABLE.includes(os.status) || (!os.requiresApproval && ['Approved', 'InProgress', 'WaitingParts'].includes(os.status));
  const final = ['Closed', 'Canceled'].includes(os.status);

  return (
    <>
      <PageHeader
        title={t('number', { number: os.number })}
        subtitle={`${os.typeName} · ${t('openedAt', { date: formatDate(os.openedAt) })}`}
        onBack={() => router.push('/ordens-servico')}
        actions={<StatusChip label={t(`status_${os.status as 'Open'}`)} tone={STATUS_TONE[os.status] ?? 'neutral'} />}
      />
      <Stack spacing={2}>
        {error && <Alert severity="error">{error}</Alert>}
        {info && (
          <Alert severity="success" onClose={() => setInfo(null)}>
            {info}
          </Alert>
        )}
        {os.warrantyAlert && <Alert severity="warning">{t('warranty', { number: os.warrantyAlert.number, date: formatDate(os.warrantyAlert.warrantyUntil) })}</Alert>}

        <Summary os={os} t={t} onSaved={() => void query.refetch()} onError={setError} />

        <Paper variant="outlined" sx={{ p: 2 }}>
          <Typography variant="subtitle1" fontWeight={700} gutterBottom>
            {t('items')}
          </Typography>
          <Items os={os} t={t} editable={editable} run={run} />
          {editable && <AddItem os={os} t={t} run={run} />}
          <Stack direction="row" spacing={2} sx={{ mt: 1.5, justifyContent: 'flex-end', flexWrap: 'wrap' }}>
            {os.status !== 'Approved' && os.requiresApproval && os.items.length > 0 && EDITABLE.includes(os.status) && (
              <Typography color="text.secondary">
                {t('proposedTotal')}: {formatMoney(proposedTotal(os.items))}
              </Typography>
            )}
            <Typography fontWeight={700}>
              {t('total')}: {formatMoney(os.total)}
            </Typography>
          </Stack>
        </Paper>

        {os.status === 'QuoteSent' && os.quoteExpiresAt && <Alert severity="info">{t('quoteSent', { version: os.quoteVersion, date: formatDate(os.quoteExpiresAt) })}</Alert>}
        {os.approvedBy && os.decidedAt && <Typography color="text.secondary">{t('approvedInfo', { name: os.approvedBy, date: `${formatDate(os.decidedAt)} ${formatTime(os.decidedAt)}` })}</Typography>}
        {os.warrantyUntil && <Typography color="text.secondary">{t('warrantyUntil', { date: formatDate(os.warrantyUntil) })}</Typography>}

        {!final && (
          <Stack direction="row" spacing={1} useFlexGap sx={{ flexWrap: 'wrap' }}>
            {os.status === 'Open' && <Button variant="outlined" onClick={() => void stage('Diagnosing')}>{t('startDiagnosis')}</Button>}
            {os.requiresApproval && ['Open', 'Diagnosing'].includes(os.status) && os.items.length > 0 && (
              <Button variant="contained" onClick={() => void run(() => sendServiceOrderQuote(os.id))}>
                {t('sendQuote')}
              </Button>
            )}
            {os.status === 'QuoteSent' && (
              <>
                <Button variant="contained" onClick={() => setDialog('decision')}>{t('registerDecision')}</Button>
                {os.quoteToken && <Button onClick={() => void copy(`/orcamento/${os.quoteToken}`)}>{t('copyQuoteLink')}</Button>}
              </>
            )}
            {(os.status === 'Approved' || (!os.requiresApproval && ['Open', 'Diagnosing'].includes(os.status))) && (
              <Button variant="contained" onClick={() => void stage('InProgress')}>{t('startWork')}</Button>
            )}
            {['Approved', 'InProgress'].includes(os.status) && <Button onClick={() => void stage('WaitingParts')}>{t('waitParts')}</Button>}
            {os.status === 'WaitingParts' && <Button variant="contained" onClick={() => void stage('InProgress')}>{t('resume')}</Button>}
            {os.status === 'InProgress' && <Button variant="contained" color="success" onClick={() => void stage('Completed')}>{t('complete')}</Button>}
            {os.status === 'Completed' && <Button variant="contained" color="success" onClick={() => setDialog('deliver')}>{t('deliver')}</Button>}
            {os.status === 'Rejected' && <Button variant="contained" onClick={() => void run(() => deliverServiceOrder(os.id, { payments: [] }))}>{t('giveBack')}</Button>}
            {os.status === 'Delivered' && <Button variant="contained" onClick={() => void run(() => closeServiceOrder(os.id))}>{t('close')}</Button>}
            <Button onClick={() => void copy(`/os/${os.trackingToken}`)}>{t('copyTrackingLink')}</Button>
            {!['Delivered', 'Closed', 'Canceled'].includes(os.status) && (
              <Button color="error" onClick={() => setDialog('cancel')}>
                {t('cancel')}
              </Button>
            )}
          </Stack>
        )}

        <Paper variant="outlined" sx={{ p: 2 }}>
          <Typography variant="subtitle1" fontWeight={700} gutterBottom>
            {t('history')}
          </Typography>
          <Stack spacing={0.5}>
            {[...os.history].reverse().map((h, i) => (
              <Typography key={`${h.at}-${i}`} variant="body2">
                <Box component="span" sx={{ color: 'text.secondary', mr: 1 }}>
                  {formatDate(h.at).slice(0, 5)} {formatTime(h.at)}
                </Box>
                {t(`status_${h.status as 'Open'}`)}
                {h.note ? ` — ${h.note}` : ''}
              </Typography>
            ))}
          </Stack>
        </Paper>
      </Stack>

      {dialog === 'decision' && <DecisionDialog os={os} t={t} onClose={() => setDialog(null)} run={run} />}
      {dialog === 'deliver' && <DeliverDialog os={os} t={t} onClose={() => setDialog(null)} run={run} />}
      {dialog === 'cancel' && <CancelDialog os={os} t={t} onClose={() => setDialog(null)} run={run} />}
    </>
  );
}

type Run = (fn: () => Promise<unknown>) => Promise<void>;

function Summary({ os, t, onSaved, onError }: { os: ServiceOrderDto; t: T; onSaved: () => void; onError: (m: string) => void }) {
  const [diagnosis, setDiagnosis] = useState(os.diagnosis ?? '');
  const [priority, setPriority] = useState(os.priority);
  const [due, setDue] = useState(os.dueAt ? new Date(os.dueAt).toLocaleDateString('sv-SE') : '');
  const closed = ['Delivered', 'Closed', 'Canceled'].includes(os.status);
  const changed = diagnosis !== (os.diagnosis ?? '') || priority !== os.priority || due !== (os.dueAt ? new Date(os.dueAt).toLocaleDateString('sv-SE') : '');
  const save = async () => {
    try {
      await updateServiceOrder(os.id, { diagnosis: diagnosis || null, technicianUserId: os.technicianUserId, priority, dueAt: due ? new Date(`${due}T18:00:00`).toISOString() : null });
      onSaved();
    } catch (e) {
      onError(apiMessage(e, t('error')));
    }
  };
  return (
    <Paper variant="outlined" sx={{ p: 2 }}>
      <Stack spacing={1.5}>
        <Box>
          <Typography variant="subtitle1" fontWeight={700}>
            {os.customerName}
          </Typography>
          <Typography color="text.secondary">{[os.customerPhone ? formatPhone(os.customerPhone) : null, os.assetLabel].filter(Boolean).join(' · ')}</Typography>
        </Box>
        <Box>
          <Typography variant="overline" color="text.secondary">
            {t('report')}
          </Typography>
          <Typography sx={{ whiteSpace: 'pre-wrap' }}>{os.report}</Typography>
        </Box>
        <TextField label={t('diagnosis')} value={diagnosis} onChange={(e) => setDiagnosis(e.target.value)} multiline minRows={2} disabled={closed} slotProps={{ htmlInput: { maxLength: 4000 } }} />
        <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1.5} sx={{ alignItems: { sm: 'center' } }}>
          <TextField select label={t('priority')} value={priority} onChange={(e) => setPriority(e.target.value)} disabled={closed} sx={{ width: { sm: 150 }, flexShrink: 0 }}>
            {PRIORITIES.map((p) => (
              <MenuItem key={p} value={p}>
                {t(`priority_${p}`)}
              </MenuItem>
            ))}
          </TextField>
          <Box sx={{ width: { sm: 180 }, flexShrink: 0 }}>
            <DateField label={t('dueAt')} value={due} onChange={setDue} disabled={closed} />
          </Box>
          <Box sx={{ flex: 1 }} />
          {changed && (
            <Button variant="contained" onClick={() => void save()} sx={{ flexShrink: 0 }}>
              {t('saveDiagnosis')}
            </Button>
          )}
        </Stack>
      </Stack>
    </Paper>
  );
}

function Items({ os, t, editable, run }: { os: ServiceOrderDto; t: T; editable: boolean; run: Run }) {
  if (os.items.length === 0) return <Typography color="text.secondary">{t('noItems')}</Typography>;
  const canApply = ['InProgress', 'WaitingParts'].includes(os.status);
  return (
    <Stack spacing={0.75}>
      {os.items.map((i) => (
        <Stack key={i.id} direction="row" spacing={1} sx={{ alignItems: 'center', flexWrap: 'wrap', opacity: i.status === 'Rejected' ? 0.55 : 1 }} useFlexGap>
          <Chip size="small" label={t(`kind_${i.kind as 'Part'}`)} variant="outlined" />
          <Box sx={{ flex: 1, minWidth: 160 }}>
            <Typography noWrap>{i.description}</Typography>
            <Typography variant="body2" color="text.secondary">
              {i.quantity} × {formatMoney(i.unitPrice)}
              {i.optionGroup ? ` · ${i.optionGroup}` : ''}
            </Typography>
          </Box>
          {(os.status !== 'Open' && os.status !== 'Diagnosing') && <StatusChip label={t(`itemStatus_${i.status as 'Proposed'}`)} tone={ITEM_TONE[i.status] ?? 'neutral'} />}
          {i.applied && <StatusChip label={t('applied')} tone="success" />}
          <Typography sx={{ width: 90, textAlign: 'right' }}>{formatMoney(i.total)}</Typography>
          {canApply && i.kind === 'Part' && i.status === 'Approved' && !i.applied && (
            <Button size="small" variant="outlined" onClick={() => void run(() => applyServiceOrderPart(os.id, i.id))}>
              {t('apply')}
            </Button>
          )}
          {editable && (
            <IconButton aria-label={t('remove')} size="small" onClick={() => void run(() => removeServiceOrderItem(os.id, i.id))}>
              <DeleteOutlineIcon fontSize="small" />
            </IconButton>
          )}
        </Stack>
      ))}
    </Stack>
  );
}

function AddItem({ os, t, run }: { os: ServiceOrderDto; t: T; run: Run }) {
  const [item, setItem] = useState<PickedItem | null>(null);
  const [quantity, setQuantity] = useState(1);
  const [group, setGroup] = useState('');
  return (
    <Stack direction={{ xs: 'column', md: 'row' }} spacing={1} sx={{ mt: 1.5, alignItems: { md: 'center' } }}>
      <Box sx={{ flex: 1, minWidth: 220 }}>
        <ItemPicker value={item} onChange={setItem} label={t('item')} includeServices />
      </Box>
      <TextField type="number" label={t('quantity')} value={quantity} onChange={(e) => setQuantity(Math.max(0, Number(e.target.value) || 0))} sx={{ width: { md: 90 }, flexShrink: 0 }} />
      <TextField label={t('optionGroup')} value={group} onChange={(e) => setGroup(e.target.value)} sx={{ width: { md: 190 }, flexShrink: 0 }} slotProps={{ htmlInput: { maxLength: 60 } }} />
      <Button
        variant="outlined"
        disabled={!item || quantity <= 0}
        sx={{ flexShrink: 0 }}
        onClick={() =>
          void run(async () => {
            await addServiceOrderItem(os.id, { itemId: item!.id, variantId: null, quantity, optionGroup: group.trim() || null });
            setItem(null);
            setQuantity(1);
          })
        }
      >
        {t('addItem')}
      </Button>
    </Stack>
  );
}

function DecisionDialog({ os, t, onClose, run }: { os: ServiceOrderDto; t: T; onClose: () => void; run: Run }) {
  const [approved, setApproved] = useState<string[]>(os.items.filter((i) => !i.optionGroup).map((i) => i.id));
  const [by, setBy] = useState('');
  const toggle = (id: string, group: string | null) =>
    setApproved((cur) => (cur.includes(id) ? cur.filter((x) => x !== id) : [...cur.filter((x) => !group || os.items.find((i) => i.id === x)?.optionGroup !== group), id]));
  return (
    <ResponsiveDialog
      open
      title={t('registerDecision')}
      onClose={onClose}
      actions={
        <Button variant="contained" disabled={!by.trim()} onClick={() => void run(async () => { await decideServiceOrderQuote(os.id, { approvedItemIds: approved, approvedBy: by }); onClose(); })}>
          {t('confirmDecision')}
        </Button>
      }
    >
      <Stack spacing={1} sx={{ minWidth: { sm: 440 } }}>
        <Typography variant="body2" color="text.secondary">
          {t('decisionHint')}
        </Typography>
        {os.items.map((i) => (
          <FormControlLabel
            key={i.id}
            control={<Checkbox checked={approved.includes(i.id)} onChange={() => toggle(i.id, i.optionGroup)} />}
            label={`${i.description}${i.optionGroup ? ` (${i.optionGroup})` : ''} · ${formatMoney(i.total)}`}
          />
        ))}
        <TextField label={t('approvedBy')} value={by} onChange={(e) => setBy(e.target.value)} />
      </Stack>
    </ResponsiveDialog>
  );
}

function DeliverDialog({ os, t, onClose, run }: { os: ServiceOrderDto; t: T; onClose: () => void; run: Run }) {
  const [method, setMethod] = useState<(typeof METHODS)[number]>('Pix');
  const [received, setReceived] = useState(os.total);
  const payments = os.total > 0 ? [{ method, amount: os.total, received: method === 'Cash' ? received : null, reference: null }] : [];
  return (
    <ResponsiveDialog
      open
      title={t('deliver')}
      onClose={onClose}
      actions={
        <Button variant="contained" color="success" disabled={method === 'Cash' && received < os.total} onClick={() => void run(async () => { await deliverServiceOrder(os.id, { payments }); onClose(); })}>
          {t('deliverConfirm')}
        </Button>
      }
    >
      <Stack spacing={1.5} sx={{ minWidth: { sm: 380 } }}>
        <Typography variant="h6">{t('toPay', { value: formatMoney(os.total) })}</Typography>
        {os.total > 0 && (
          <TextField select label={t('payment')} value={method} onChange={(e) => setMethod(e.target.value as (typeof METHODS)[number])}>
            {METHODS.map((m) => (
              <MenuItem key={m} value={m}>
                {t(`method${m}`)}
              </MenuItem>
            ))}
          </TextField>
        )}
        {os.total > 0 && method === 'Cash' && <MoneyField label={t('received')} value={received} onChange={setReceived} />}
      </Stack>
    </ResponsiveDialog>
  );
}

function CancelDialog({ os, t, onClose, run }: { os: ServiceOrderDto; t: T; onClose: () => void; run: Run }) {
  const [reason, setReason] = useState('');
  return (
    <ResponsiveDialog
      open
      title={t('cancel')}
      onClose={onClose}
      actions={
        <Button color="error" variant="contained" disabled={!reason.trim()} onClick={() => void run(async () => { await cancelServiceOrder(os.id, { reason }); onClose(); })}>
          {t('confirmCancel')}
        </Button>
      }
    >
      <TextField label={t('cancelReason')} value={reason} onChange={(e) => setReason(e.target.value)} sx={{ minWidth: { sm: 380 } }} slotProps={{ htmlInput: { maxLength: 300 } }} />
    </ResponsiveDialog>
  );
}
