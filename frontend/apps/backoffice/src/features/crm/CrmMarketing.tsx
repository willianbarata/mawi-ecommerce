'use client';

import AddIcon from '@mui/icons-material/Add';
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
import Step from '@mui/material/Step';
import StepLabel from '@mui/material/StepLabel';
import Stepper from '@mui/material/Stepper';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import {
  adjustLoyalty,
  createCampaign,
  createPipeline,
  createSegment,
  createStampCard,
  okData,
  previewSegment,
  redeemLoyalty,
  redeemStampReward,
  refreshCustomerMetrics,
  scheduleCampaign,
  updateCrmSettings,
  updateLoyaltyProgram,
  updatePipeline,
  updateSegment,
  updateStampCard,
  useGetCampaignMetrics,
  useGetCrmSettings,
  useGetLoyaltyLedger,
  useGetLoyaltyProgram,
  useListCampaigns,
  useListPipelines,
  useListSegments,
  useListStampCards,
  type CampaignDto,
  type CustomerListItemDto,
  type PipelineDto,
  type CrmSegmentDto,
  type SegmentPreviewDto,
  type StampCardDto,
} from '@mawi/api-client';
import { DateField, EmptyState, ResponsiveDialog, StatusChip } from '@mawi/ui';
import { formatDate, formatMoney } from '@mawi/utils';
import { useTranslations } from 'next-intl';
import { useEffect, useState } from 'react';
import { ItemPicker, type PickedItem } from '@/features/inventory/ItemPicker';
import { apiMessage } from '@/features/storefront/store';
import { renderCampaign, RFM_CLASSES, toFilter } from './crm';
import { CustomerSearch, type T } from './CrmScreens';

const localDay = (d: Date) => new Date(d.getTime() - d.getTimezoneOffset() * 60000).toISOString().slice(0, 10);

// ============================================================ Segmentos

type SegmentForm = Record<string, string | boolean | string[]>;

const fromFilter = (f?: CrmSegmentDto['filter']): SegmentForm => ({
  minOrders: f?.minOrders?.toString() ?? '',
  maxOrders: f?.maxOrders?.toString() ?? '',
  minTotal: f?.minTotal?.toString() ?? '',
  minAvgTicket: f?.minAvgTicket?.toString() ?? '',
  inactiveDays: f?.inactiveDays?.toString() ?? '',
  activeWithinDays: f?.activeWithinDays?.toString() ?? '',
  classes: f?.classes ?? [],
  tags: (f?.tags ?? []).join(', '),
  birthdayThisMonth: f?.birthdayThisMonth ?? false,
  consent: f?.consent ?? '',
});

export function SegmentsPanel() {
  const t = useTranslations('crm');
  const query = useListSegments();
  const segments = okData(query.data) ?? [];
  const [editing, setEditing] = useState<CrmSegmentDto | 'new' | null>(null);
  return (
    <Stack spacing={1.5}>
      <Box>
        <Button variant="contained" startIcon={<AddIcon />} onClick={() => setEditing('new')}>
          {t('newSegment')}
        </Button>
      </Box>
      {segments.length === 0 && <EmptyState title={t('segmentsEmpty')} />}
      {segments.map((s) => (
        <Paper key={s.id} variant="outlined" onClick={() => setEditing(s)} sx={{ p: 1.25, cursor: 'pointer' }}>
          <Typography fontWeight={600}>{s.name}</Typography>
        </Paper>
      ))}
      {editing && <SegmentDialog t={t} segment={editing === 'new' ? null : editing} onClose={() => setEditing(null)} onDone={() => { setEditing(null); void query.refetch(); }} />}
    </Stack>
  );
}

/** Construtor de segmentos com contagem em tempo real (F11-FE-04). */
function SegmentDialog({ t, segment, onClose, onDone }: { t: T; segment: CrmSegmentDto | null; onClose: () => void; onDone: () => void }) {
  const [name, setName] = useState(segment?.name ?? '');
  const [form, setForm] = useState<SegmentForm>(fromFilter(segment?.filter));
  const [preview, setPreview] = useState<SegmentPreviewDto | null>(null);
  const [error, setError] = useState<string | null>(null);
  const set = (k: string, v: string | boolean | string[]) => setForm((f) => ({ ...f, [k]: v }));
  useEffect(() => {
    const timer = setTimeout(() => {
      previewSegment(toFilter(form))
        .then((r) => setPreview(okData(r) ?? null))
        .catch(() => setPreview(null));
    }, 350);
    return () => clearTimeout(timer);
  }, [form]);
  const save = async () => {
    try {
      const body = { id: null, name, filter: toFilter(form) };
      await (segment ? updateSegment(segment.id, body) : createSegment(body));
      onDone();
    } catch (e) {
      setError(apiMessage(e, t('error')));
    }
  };
  const Num = ({ k }: { k: string }) => (
    <TextField size="small" type="number" label={t(k as 'minOrders')} value={form[k] as string} onChange={(e) => set(k, e.target.value)} />
  );
  return (
    <ResponsiveDialog open title={segment?.name ?? t('newSegment')} onClose={onClose} actions={<Button variant="contained" disabled={!name.trim()} onClick={() => void save()}>{t('save')}</Button>}>
      <Stack spacing={1.5} sx={{ minWidth: { sm: 560 } }}>
        {error && <Alert severity="error">{error}</Alert>}
        <TextField label={t('segmentName')} value={name} onChange={(e) => setName(e.target.value)} />
        <Box sx={{ display: 'grid', gap: 1.5, gridTemplateColumns: { xs: '1fr', sm: '1fr 1fr' } }}>
          <Num k="minOrders" />
          <Num k="maxOrders" />
          <Num k="minTotal" />
          <Num k="minAvgTicket" />
          <Num k="inactiveDays" />
          <Num k="activeWithinDays" />
        </Box>
        <Stack direction="row" spacing={0.75} useFlexGap sx={{ flexWrap: 'wrap', alignItems: 'center' }}>
          <Typography variant="body2" color="text.secondary">
            {t('classes')}:
          </Typography>
          {RFM_CLASSES.map((c) => {
            const on = (form.classes as string[]).includes(c);
            return <Chip key={c} label={t(`class_${c}`)} color={on ? 'primary' : 'default'} variant={on ? 'filled' : 'outlined'} onClick={() => set('classes', on ? (form.classes as string[]).filter((x) => x !== c) : [...(form.classes as string[]), c])} />;
          })}
        </Stack>
        <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1.5}>
          <TextField size="small" label={t('tags')} value={form.tags as string} onChange={(e) => set('tags', e.target.value)} sx={{ flex: 1 }} />
          <TextField size="small" select label={t('consent')} value={form.consent as string} onChange={(e) => set('consent', e.target.value)} sx={{ width: { sm: 200 } }} slotProps={{ select: { displayEmpty: true }, inputLabel: { shrink: true } }}>
            <MenuItem value="">{t('consentAny')}</MenuItem>
            <MenuItem value="marketing_whatsapp">{t('consent_marketing_whatsapp')}</MenuItem>
            <MenuItem value="marketing_email">{t('consent_marketing_email')}</MenuItem>
          </TextField>
        </Stack>
        <FormControlLabel control={<Checkbox checked={Boolean(form.birthdayThisMonth)} onChange={(e) => set('birthdayThisMonth', e.target.checked)} />} label={t('birthdayMonth')} />
        {preview && (
          <Alert severity="info">
            <Typography fontWeight={700}>{t('matches', { count: preview.count })}</Typography>
            {preview.sample.slice(0, 5).map((m) => (
              <Typography key={m.customerId} variant="body2">
                {m.name}
                {m.class ? ` · ${t(`class_${m.class as 'New'}`)}` : ''} · {formatMoney(m.total)}
              </Typography>
            ))}
          </Alert>
        )}
      </Stack>
    </ResponsiveDialog>
  );
}

// ============================================================ Campanhas (assistente)

const CAMPAIGN_TONE: Record<string, 'neutral' | 'info' | 'success' | 'danger'> = { Draft: 'neutral', Scheduled: 'info', Sent: 'success', Canceled: 'danger' };

export function CampaignsPanel() {
  const t = useTranslations('crm');
  const query = useListCampaigns();
  const campaigns = okData(query.data) ?? [];
  const [creating, setCreating] = useState(false);
  const [metrics, setMetrics] = useState<CampaignDto | null>(null);
  return (
    <Stack spacing={1.5}>
      <Stack direction="row" spacing={1} sx={{ alignItems: 'center' }}>
        <Typography variant="body2" color="text.secondary" sx={{ flex: 1 }}>
          {t('rules')}
        </Typography>
        <Button variant="contained" startIcon={<AddIcon />} onClick={() => setCreating(true)}>
          {t('newCampaign')}
        </Button>
      </Stack>
      {campaigns.length === 0 && <EmptyState title={t('campaignsEmpty')} />}
      {campaigns.map((c) => (
        <Paper key={c.id} variant="outlined" onClick={() => setMetrics(c)} sx={{ p: 1.25, display: 'flex', gap: 1.5, alignItems: 'center', flexWrap: 'wrap', cursor: 'pointer' }}>
          <Box sx={{ flex: 1, minWidth: 200 }}>
            <Typography fontWeight={600}>{c.name}</Typography>
            <Typography variant="body2" color="text.secondary">
              {t(`channel_${c.channel as 'WhatsApp'}`)}
              {c.sentAt ? ` · ${formatDate(c.sentAt)}` : c.scheduledAt ? ` · ${formatDate(c.scheduledAt)}` : ''}
              {c.status === 'Sent' ? ` · ${t('campaignNumbers', { sent: c.sent, excluded: c.excluded })}` : ''}
            </Typography>
          </Box>
          <StatusChip label={t(`campaignStatus_${c.status as 'Draft'}`)} tone={CAMPAIGN_TONE[c.status] ?? 'neutral'} />
        </Paper>
      ))}
      {creating && <CampaignWizard t={t} onClose={() => setCreating(false)} onDone={() => { setCreating(false); void query.refetch(); }} />}
      {metrics && <CampaignMetrics t={t} campaign={metrics} onClose={() => setMetrics(null)} />}
    </Stack>
  );
}

function CampaignWizard({ t, onClose, onDone }: { t: T; onClose: () => void; onDone: () => void }) {
  const segments = okData(useListSegments().data) ?? [];
  const [step, setStep] = useState(0);
  const [form, setForm] = useState({ name: '', segmentId: '', channel: 'WhatsApp', message: 'Olá, {nome}! ', coupon: '', when: 'now', day: localDay(new Date(Date.now() + 86400000)), time: '10:00' });
  const [count, setCount] = useState<number | null>(null);
  const [error, setError] = useState<string | null>(null);
  const segment = segments.find((s) => s.id === form.segmentId);
  useEffect(() => {
    if (!segment) return;
    previewSegment(segment.filter).then((r) => setCount(okData(r)?.count ?? null)).catch(() => setCount(null));
  }, [segment]);
  const steps = [t('stepAudience'), t('stepMessage'), t('stepOffer'), t('stepSchedule'), t('stepReview')];
  const valid = [Boolean(form.name.trim() && form.segmentId), form.message.trim().length > 0, true, true, true];
  const send = async () => {
    try {
      const created = okData(await createCampaign({ id: null, name: form.name, segmentId: form.segmentId, channel: form.channel, message: form.message, couponCode: form.coupon || null }));
      if (created) await scheduleCampaign(created.id, { at: form.when === 'now' ? null : new Date(`${form.day}T${form.time}:00`).toISOString() });
      onDone();
    } catch (e) {
      setError(apiMessage(e, t('error')));
    }
  };
  return (
    <ResponsiveDialog
      open
      title={t('newCampaign')}
      onClose={onClose}
      actions={
        <Stack direction="row" spacing={1}>
          {step > 0 && <Button onClick={() => setStep(step - 1)}>{t('back')}</Button>}
          {step < 4 ? (
            <Button variant="contained" disabled={!valid[step]} onClick={() => setStep(step + 1)}>
              {t('next')}
            </Button>
          ) : (
            <Button variant="contained" onClick={() => void send()}>
              {t('send')}
            </Button>
          )}
        </Stack>
      }
    >
      <Stack spacing={2} sx={{ minWidth: { sm: 560 } }}>
        <Stepper activeStep={step} alternativeLabel>
          {steps.map((s) => (
            <Step key={s}>
              <StepLabel>{s}</StepLabel>
            </Step>
          ))}
        </Stepper>
        {error && <Alert severity="error">{error}</Alert>}
        {step === 0 && (
          <>
            <TextField label={t('campaignName')} value={form.name} onChange={(e) => setForm({ ...form, name: e.target.value })} />
            <TextField select label={t('segment')} value={form.segmentId} onChange={(e) => setForm({ ...form, segmentId: e.target.value })}>
              {segments.map((s) => (
                <MenuItem key={s.id} value={s.id}>
                  {s.name}
                </MenuItem>
              ))}
            </TextField>
            {count != null && <Typography color="text.secondary">{t('matches', { count })}</Typography>}
          </>
        )}
        {step === 1 && (
          <>
            <TextField select label={t('channel')} value={form.channel} onChange={(e) => setForm({ ...form, channel: e.target.value })}>
              <MenuItem value="WhatsApp">{t('channel_WhatsApp')}</MenuItem>
              <MenuItem value="Email">{t('channel_Email')}</MenuItem>
            </TextField>
            <TextField label={t('message')} value={form.message} onChange={(e) => setForm({ ...form, message: e.target.value })} multiline minRows={4} helperText={t('messageHint')} slotProps={{ htmlInput: { maxLength: 1000 } }} />
          </>
        )}
        {step === 2 && <TextField label={t('coupon')} value={form.coupon} onChange={(e) => setForm({ ...form, coupon: e.target.value.toUpperCase() })} />}
        {step === 3 && (
          <>
            <TextField select label={t('stepSchedule')} value={form.when} onChange={(e) => setForm({ ...form, when: e.target.value })}>
              <MenuItem value="now">{t('sendNow')}</MenuItem>
              <MenuItem value="later">{t('scheduleAt')}</MenuItem>
            </TextField>
            {form.when === 'later' && (
              <Stack direction="row" spacing={1.5}>
                <Box sx={{ flex: 1 }}>
                  <DateField label={t('scheduleAt')} value={form.day} onChange={(v) => setForm({ ...form, day: v })} />
                </Box>
                <TextField type="time" label={t('scheduleAt')} value={form.time} onChange={(e) => setForm({ ...form, time: e.target.value })} sx={{ width: 130 }} slotProps={{ inputLabel: { shrink: true } }} />
              </Stack>
            )}
            <Typography variant="body2" color="text.secondary">
              {t('rules')}
            </Typography>
          </>
        )}
        {step === 4 && (
          <Paper variant="outlined" sx={{ p: 2 }}>
            <Typography fontWeight={700}>{form.name}</Typography>
            <Typography color="text.secondary">
              {segment?.name} · {count != null ? t('matches', { count }) : ''} · {t(`channel_${form.channel as 'WhatsApp'}`)}
            </Typography>
            <Typography variant="overline" color="text.secondary">
              {t('preview')}
            </Typography>
            <Typography sx={{ whiteSpace: 'pre-wrap' }}>{renderCampaign(form.message, 'Maria Silva', form.coupon)}</Typography>
          </Paper>
        )}
      </Stack>
    </ResponsiveDialog>
  );
}

function CampaignMetrics({ t, campaign, onClose }: { t: T; campaign: CampaignDto; onClose: () => void }) {
  const metrics = okData(useGetCampaignMetrics(campaign.id).data);
  return (
    <ResponsiveDialog open title={campaign.name} onClose={onClose}>
      <Stack spacing={1.5} sx={{ minWidth: { sm: 480 } }}>
        <Typography sx={{ whiteSpace: 'pre-wrap' }} color="text.secondary">
          {campaign.message}
        </Typography>
        {metrics && (
          <>
            <Typography fontWeight={700}>{t('campaignNumbers', { sent: metrics.sent, excluded: metrics.excluded })}</Typography>
            <Typography>{t('converted', { count: metrics.converted, revenue: formatMoney(metrics.revenue) })}</Typography>
            {metrics.reasons.length > 0 && (
              <>
                <Typography variant="subtitle2">{t('exclusions')}</Typography>
                {metrics.reasons.map((r) => (
                  <Typography key={r.reason} variant="body2">
                    {r.reason}: {r.count}
                  </Typography>
                ))}
                <Box sx={{ maxHeight: 220, overflowY: 'auto' }}>
                  {metrics.exclusions.map((x) => (
                    <Typography key={x.customerId} variant="body2" color="text.secondary">
                      {x.name} — {x.reason}
                    </Typography>
                  ))}
                </Box>
              </>
            )}
          </>
        )}
      </Stack>
    </ResponsiveDialog>
  );
}

// ============================================================ Fidelidade

export function LoyaltyPanel() {
  const t = useTranslations('crm');
  const programQuery = useGetLoyaltyProgram();
  const program = okData(programQuery.data);
  const cards = useListStampCards();
  const [form, setForm] = useState<{ type: string; active: boolean; cashbackPercent: number; pointsPerReal: number; pointValue: number; expirationDays: number; minimumRedeem: number } | null>(null);
  const [info, setInfo] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [editingCard, setEditingCard] = useState<StampCardDto | 'new' | null>(null);
  const [customer, setCustomer] = useState<CustomerListItemDto | null>(null);
  useEffect(() => {
    if (program && !form) setForm({ ...program });
  }, [program, form]);
  if (!form) return null;
  const save = async () => {
    try {
      await updateLoyaltyProgram({ ...form, excludedItemIds: program?.excludedItemIds ?? [] });
      setInfo(t('saved'));
      setError(null);
    } catch (e) {
      setError(apiMessage(e, t('error')));
    }
  };
  return (
    <Stack spacing={2}>
      <Paper variant="outlined" sx={{ p: 2 }}>
        <Typography variant="subtitle1" fontWeight={700} gutterBottom>
          {t('loyaltyProgram')}
        </Typography>
        <Stack spacing={1.5} sx={{ maxWidth: 560 }}>
          {info && <Alert severity="success" onClose={() => setInfo(null)}>{info}</Alert>}
          {error && <Alert severity="error">{error}</Alert>}
          <FormControlLabel control={<Checkbox checked={form.active} onChange={(e) => setForm({ ...form, active: e.target.checked })} />} label={t('loyaltyActive')} />
          <TextField select label={t('loyaltyType')} value={form.type} onChange={(e) => setForm({ ...form, type: e.target.value })}>
            <MenuItem value="Cashback">{t('loyalty_Cashback')}</MenuItem>
            <MenuItem value="Points">{t('loyalty_Points')}</MenuItem>
          </TextField>
          {form.type === 'Cashback' ? (
            <TextField type="number" label={t('cashbackPercent')} value={form.cashbackPercent} onChange={(e) => setForm({ ...form, cashbackPercent: Number(e.target.value) || 0 })} />
          ) : (
            <Stack direction="row" spacing={1.5}>
              <TextField type="number" label={t('pointsPerReal')} value={form.pointsPerReal} onChange={(e) => setForm({ ...form, pointsPerReal: Number(e.target.value) || 0 })} />
              <TextField type="number" label={t('pointValue')} value={form.pointValue} onChange={(e) => setForm({ ...form, pointValue: Number(e.target.value) || 0 })} />
            </Stack>
          )}
          <Stack direction="row" spacing={1.5}>
            <TextField type="number" label={t('expirationDays')} value={form.expirationDays} onChange={(e) => setForm({ ...form, expirationDays: Math.max(0, Number(e.target.value) || 0) })} />
            <TextField type="number" label={t('minimumRedeem')} value={form.minimumRedeem} onChange={(e) => setForm({ ...form, minimumRedeem: Math.max(0, Number(e.target.value) || 0) })} />
          </Stack>
          <Box>
            <Button variant="contained" onClick={() => void save()}>
              {t('save')}
            </Button>
          </Box>
        </Stack>
      </Paper>

      <Paper variant="outlined" sx={{ p: 2 }}>
        <Stack direction="row" sx={{ alignItems: 'center', mb: 1 }}>
          <Typography variant="subtitle1" fontWeight={700} sx={{ flex: 1 }}>
            {t('stampCards')}
          </Typography>
          <Button startIcon={<AddIcon />} onClick={() => setEditingCard('new')}>
            {t('newStampCard')}
          </Button>
        </Stack>
        {(okData(cards.data) ?? []).map((c) => (
          <Paper key={c.id} variant="outlined" onClick={() => setEditingCard(c)} sx={{ p: 1, mb: 0.75, cursor: 'pointer', opacity: c.active ? 1 : 0.5 }}>
            <Typography fontWeight={600}>{c.name}</Typography>
            <Typography variant="body2" color="text.secondary">
              {t('stampsProgress', { stamps: 0, required: c.required })} · {c.reward}
            </Typography>
          </Paper>
        ))}
      </Paper>

      <Paper variant="outlined" sx={{ p: 2 }}>
        <Typography variant="subtitle1" fontWeight={700} gutterBottom>
          {t('ledger')}
        </Typography>
        <Box sx={{ maxWidth: 460, mb: 1.5 }}>
          <CustomerSearch t={t} value={customer} onChange={setCustomer} />
        </Box>
        {customer && <Ledger t={t} customerId={customer.id} />}
      </Paper>
      {editingCard && <StampCardDialog t={t} card={editingCard === 'new' ? null : editingCard} onClose={() => setEditingCard(null)} onDone={() => { setEditingCard(null); void cards.refetch(); }} />}
    </Stack>
  );
}

/** Extrato do cliente: saldo, link público, resgate e cartões de selos (também usado na ficha 360). */
export function Ledger({ t, customerId }: { t: T; customerId: string }) {
  const query = useGetLoyaltyLedger(customerId);
  const ledger = okData(query.data);
  const [amount, setAmount] = useState(0);
  const [adjust, setAdjust] = useState({ amount: 0, description: '' });
  const [error, setError] = useState<string | null>(null);
  const [info, setInfo] = useState<string | null>(null);
  if (!ledger) return null;
  const run = async (fn: () => Promise<unknown>) => {
    try {
      await fn();
      setError(null);
      void query.refetch();
    } catch (e) {
      setError(apiMessage(e, t('error')));
    }
  };
  const copy = async () => {
    await navigator.clipboard?.writeText(`${window.location.origin.replace(':3000', ':3001')}/fidelidade/${ledger.token}`);
    setInfo(t('copied'));
  };
  return (
    <Stack spacing={1}>
      {error && <Alert severity="error">{error}</Alert>}
      {info && <Alert severity="success" onClose={() => setInfo(null)}>{info}</Alert>}
      <Typography fontWeight={700}>{t('balanceValue', { balance: ledger.type === 'Points' ? ledger.balance.toFixed(0) : formatMoney(ledger.balance), value: formatMoney(ledger.moneyValue) })}</Typography>
      <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1} sx={{ alignItems: { sm: 'center' } }}>
        <TextField size="small" type="number" label={t('redeemAmount')} value={amount} onChange={(e) => setAmount(Number(e.target.value) || 0)} sx={{ width: 160 }} />
        <Button disabled={amount <= 0} onClick={() => void run(() => redeemLoyalty(customerId, { amount, description: null }))}>
          {t('redeem')}
        </Button>
        <Button onClick={() => void copy()}>{t('publicLink')}</Button>
      </Stack>
      <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1} sx={{ alignItems: { sm: 'center' } }}>
        <TextField size="small" type="number" label={t('adjust')} value={adjust.amount} onChange={(e) => setAdjust({ ...adjust, amount: Number(e.target.value) || 0 })} sx={{ width: 160 }} />
        <TextField size="small" label={t('adjustDescription')} value={adjust.description} onChange={(e) => setAdjust({ ...adjust, description: e.target.value })} sx={{ flex: 1 }} />
        <Button disabled={adjust.amount === 0 || !adjust.description.trim()} onClick={() => void run(() => adjustLoyalty(customerId, adjust))}>
          {t('save')}
        </Button>
      </Stack>
      {ledger.stamps.map((s) => (
        <Stack key={s.cardId} direction="row" spacing={1} sx={{ alignItems: 'center' }}>
          <Typography sx={{ flex: 1 }}>
            {s.name}: {t('stampsProgress', { stamps: s.stamps, required: s.required })} {s.rewardsAvailable > 0 ? `· ${t('rewardsAvailable', { count: s.rewardsAvailable })}` : ''}
          </Typography>
          {s.rewardsAvailable > 0 && (
            <Button size="small" variant="contained" onClick={() => void run(() => redeemStampReward(s.cardId, { customerId }))}>
              {t('useReward')}
            </Button>
          )}
        </Stack>
      ))}
      {ledger.entries.map((e) => (
        <Stack key={e.id} direction="row" spacing={1}>
          <Typography variant="body2" color="text.secondary" sx={{ width: 90 }}>
            {formatDate(e.at)}
          </Typography>
          <Typography variant="body2" sx={{ flex: 1 }}>
            {t(`entry_${e.kind as 'Earn'}`)} · {e.description}
          </Typography>
          <Typography variant="body2" fontWeight={600}>
            {ledger.type === 'Points' ? e.amount.toFixed(0) : formatMoney(e.amount)}
          </Typography>
        </Stack>
      ))}
    </Stack>
  );
}

function StampCardDialog({ t, card, onClose, onDone }: { t: T; card: StampCardDto | null; onClose: () => void; onDone: () => void }) {
  const [form, setForm] = useState({ name: card?.name ?? '', required: card?.required ?? 10, reward: card?.reward ?? '', active: card?.active ?? true });
  const [items, setItems] = useState<{ id: string; name: string }[]>(card?.itemIds.map((id) => ({ id, name: id.slice(0, 8) })) ?? []);
  const [picked, setPicked] = useState<PickedItem | null>(null);
  const [error, setError] = useState<string | null>(null);
  const save = async () => {
    try {
      const body = { id: null, name: form.name, itemIds: items.map((i) => i.id), required: form.required, reward: form.reward, active: form.active };
      await (card ? updateStampCard(card.id, body) : createStampCard(body));
      onDone();
    } catch (e) {
      setError(apiMessage(e, t('error')));
    }
  };
  return (
    <ResponsiveDialog open title={card?.name ?? t('newStampCard')} onClose={onClose} actions={<Button variant="contained" disabled={!form.name.trim() || items.length === 0 || !form.reward.trim()} onClick={() => void save()}>{t('save')}</Button>}>
      <Stack spacing={1.5} sx={{ minWidth: { sm: 460 } }}>
        {error && <Alert severity="error">{error}</Alert>}
        <TextField label={t('stampName')} value={form.name} onChange={(e) => setForm({ ...form, name: e.target.value })} />
        <Typography variant="subtitle2">{t('stampItems')}</Typography>
        <Stack direction="row" spacing={0.75} useFlexGap sx={{ flexWrap: 'wrap' }}>
          {items.map((i) => (
            <Chip key={i.id} label={i.name} onDelete={() => setItems(items.filter((x) => x.id !== i.id))} />
          ))}
        </Stack>
        <Stack direction="row" spacing={1} sx={{ alignItems: 'center' }}>
          <Box sx={{ flex: 1 }}>
            <ItemPicker value={picked} onChange={setPicked} label={t('item')} includeServices />
          </Box>
          <Button disabled={!picked} onClick={() => { if (picked && !items.some((i) => i.id === picked.id)) setItems([...items, { id: picked.id, name: picked.name }]); setPicked(null); }}>
            {t('addItem')}
          </Button>
        </Stack>
        <Stack direction="row" spacing={1.5}>
          <TextField type="number" label={t('required')} value={form.required} onChange={(e) => setForm({ ...form, required: Math.max(2, Number(e.target.value) || 2) })} sx={{ width: 180 }} />
          <TextField label={t('reward')} value={form.reward} onChange={(e) => setForm({ ...form, reward: e.target.value })} sx={{ flex: 1 }} />
        </Stack>
        {card && <FormControlLabel control={<Checkbox checked={form.active} onChange={(e) => setForm({ ...form, active: e.target.checked })} />} label={t('loyaltyActive')} />}
      </Stack>
    </ResponsiveDialog>
  );
}

// ============================================================ Configurações (funis, silêncio, NPS, retornos)

export function CrmSettingsPanel() {
  const t = useTranslations('crm');
  const settings = okData(useGetCrmSettings().data);
  const pipelines = useListPipelines();
  const [form, setForm] = useState<{ marketingIntervalDays: number; quietStartHour: number; quietEndHour: number; surveyEnabled: boolean; surveyDelayHours: number; surveyCooldownDays: number; attributionDays: number } | null>(null);
  const [rules, setRules] = useState<{ itemId: string; itemName: string; days: number }[]>([]);
  const [picked, setPicked] = useState<PickedItem | null>(null);
  const [info, setInfo] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [editing, setEditing] = useState<PipelineDto | 'new' | null>(null);
  useEffect(() => {
    if (settings && !form) {
      setForm({ ...settings });
      setRules(settings.returnRules.map((r) => ({ ...r })));
    }
  }, [settings, form]);
  if (!form) return null;
  const run = async (fn: () => Promise<string>) => {
    try {
      setInfo(await fn());
      setError(null);
    } catch (e) {
      setError(apiMessage(e, t('error')));
    }
  };
  const N = ({ k, label }: { k: keyof typeof form; label: string }) => (
    <TextField type="number" size="small" label={label} value={form[k] as number} onChange={(e) => setForm({ ...form, [k]: Math.max(0, Number(e.target.value) || 0) })} />
  );
  return (
    <Stack spacing={2}>
      {info && <Alert severity="success" onClose={() => setInfo(null)}>{info}</Alert>}
      {error && <Alert severity="error">{error}</Alert>}
      <Paper variant="outlined" sx={{ p: 2 }}>
        <Box sx={{ display: 'grid', gap: 1.5, gridTemplateColumns: { xs: '1fr', sm: '1fr 1fr' }, maxWidth: 720 }}>
          <N k="marketingIntervalDays" label={t('marketingIntervalDays')} />
          <N k="attributionDays" label={t('attributionDays')} />
          <N k="quietStartHour" label={t('quietStart')} />
          <N k="quietEndHour" label={t('quietEnd')} />
          <N k="surveyDelayHours" label={t('surveyDelayHours')} />
          <N k="surveyCooldownDays" label={t('surveyCooldownDays')} />
        </Box>
        <FormControlLabel control={<Checkbox checked={form.surveyEnabled} onChange={(e) => setForm({ ...form, surveyEnabled: e.target.checked })} />} label={t('surveyEnabled')} />
        <Typography variant="subtitle2" sx={{ mt: 1 }}>
          {t('returnRules')}
        </Typography>
        <Typography variant="body2" color="text.secondary" gutterBottom>
          {t('returnRulesHint')}
        </Typography>
        {rules.map((r, i) => (
          <Stack key={r.itemId} direction="row" spacing={1} sx={{ alignItems: 'center', mb: 0.75 }}>
            <Typography sx={{ flex: 1 }}>{r.itemName}</Typography>
            <TextField size="small" type="number" label={t('returnDays')} value={r.days} onChange={(e) => setRules(rules.map((x, j) => (j === i ? { ...x, days: Math.max(1, Number(e.target.value) || 1) } : x)))} sx={{ width: 110 }} />
            <IconButton aria-label={t('cancel')} onClick={() => setRules(rules.filter((_, j) => j !== i))}>
              <DeleteOutlineIcon />
            </IconButton>
          </Stack>
        ))}
        <Stack direction="row" spacing={1} sx={{ alignItems: 'center', maxWidth: 560 }}>
          <Box sx={{ flex: 1 }}>
            <ItemPicker value={picked} onChange={setPicked} label={t('item')} includeServices />
          </Box>
          <Button disabled={!picked} onClick={() => { if (picked && !rules.some((r) => r.itemId === picked.id)) setRules([...rules, { itemId: picked.id, itemName: picked.name, days: 30 }]); setPicked(null); }}>
            {t('addRule')}
          </Button>
        </Stack>
        <Stack direction="row" spacing={1} sx={{ mt: 2 }}>
          <Button variant="contained" onClick={() => void run(async () => { await updateCrmSettings({ ...form, returnRules: rules }); return t('saved'); })}>
            {t('save')}
          </Button>
          <Button onClick={() => void run(async () => t('recalculated', { count: okData(await refreshCustomerMetrics()) ?? 0 }))}>{t('recalculate')}</Button>
        </Stack>
      </Paper>

      <Paper variant="outlined" sx={{ p: 2 }}>
        <Stack direction="row" sx={{ alignItems: 'center', mb: 1 }}>
          <Typography variant="subtitle1" fontWeight={700} sx={{ flex: 1 }}>
            {t('pipelines')}
          </Typography>
          <Button startIcon={<AddIcon />} onClick={() => setEditing('new')}>
            {t('newPipeline')}
          </Button>
        </Stack>
        {(okData(pipelines.data) ?? []).map((p) => (
          <Paper key={p.id} variant="outlined" onClick={() => setEditing(p)} sx={{ p: 1, mb: 0.75, cursor: 'pointer' }}>
            <Typography fontWeight={600}>{p.name}</Typography>
            <Typography variant="body2" color="text.secondary">
              {p.stages.map((s) => `${s.name} (${s.probability}%)`).join(' → ')}
            </Typography>
          </Paper>
        ))}
      </Paper>
      {editing && <PipelineDialog t={t} pipeline={editing === 'new' ? null : editing} onClose={() => setEditing(null)} onDone={() => { setEditing(null); void pipelines.refetch(); }} />}
    </Stack>
  );
}

function PipelineDialog({ t, pipeline, onClose, onDone }: { t: T; pipeline: PipelineDto | null; onClose: () => void; onDone: () => void }) {
  const [name, setName] = useState(pipeline?.name ?? '');
  const [stages, setStages] = useState(pipeline?.stages.map((s) => ({ ...s })) ?? [{ id: '00000000-0000-0000-0000-000000000000', name: '', probability: 20, slaDays: 5 }]);
  const [reasons, setReasons] = useState((pipeline?.lossReasons ?? []).join('\n'));
  const [error, setError] = useState<string | null>(null);
  const save = async () => {
    const body = { id: null, name, stages: stages.filter((s) => s.name.trim()), lossReasons: reasons.split('\n').map((r) => r.trim()).filter(Boolean) };
    try {
      await (pipeline ? updatePipeline(pipeline.id, body) : createPipeline(body));
      onDone();
    } catch (e) {
      setError(apiMessage(e, t('error')));
    }
  };
  return (
    <ResponsiveDialog open title={pipeline?.name ?? t('newPipeline')} onClose={onClose} actions={<Button variant="contained" disabled={!name.trim() || !stages.some((s) => s.name.trim())} onClick={() => void save()}>{t('save')}</Button>}>
      <Stack spacing={1.5} sx={{ minWidth: { sm: 520 } }}>
        {error && <Alert severity="error">{error}</Alert>}
        <TextField label={t('pipelineName')} value={name} onChange={(e) => setName(e.target.value)} />
        {stages.map((s, i) => (
          <Stack key={i} direction="row" spacing={1} sx={{ alignItems: 'center' }}>
            <TextField size="small" label={t('stageName')} value={s.name} onChange={(e) => setStages(stages.map((x, j) => (j === i ? { ...x, name: e.target.value } : x)))} sx={{ flex: 1 }} />
            <TextField size="small" type="number" label={t('probability')} value={s.probability} onChange={(e) => setStages(stages.map((x, j) => (j === i ? { ...x, probability: Math.min(100, Math.max(0, Number(e.target.value) || 0)) } : x)))} sx={{ width: 120 }} />
            <TextField size="small" type="number" label={t('slaDays')} value={s.slaDays} onChange={(e) => setStages(stages.map((x, j) => (j === i ? { ...x, slaDays: Math.max(0, Number(e.target.value) || 0) } : x)))} sx={{ width: 100 }} />
            <IconButton aria-label={t('cancel')} onClick={() => setStages(stages.filter((_, j) => j !== i))}>
              <DeleteOutlineIcon />
            </IconButton>
          </Stack>
        ))}
        <Box>
          <Button startIcon={<AddIcon />} onClick={() => setStages([...stages, { id: '00000000-0000-0000-0000-000000000000', name: '', probability: 50, slaDays: 5 }])}>
            {t('addStage')}
          </Button>
        </Box>
        <TextField label={t('lossReasons')} value={reasons} onChange={(e) => setReasons(e.target.value)} multiline minRows={3} />
      </Stack>
    </ResponsiveDialog>
  );
}

