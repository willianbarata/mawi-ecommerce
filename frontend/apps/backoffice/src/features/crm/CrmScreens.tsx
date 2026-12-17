'use client';

import AddIcon from '@mui/icons-material/Add';
import DeleteOutlineIcon from '@mui/icons-material/DeleteOutline';
import Alert from '@mui/material/Alert';
import Autocomplete from '@mui/material/Autocomplete';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import IconButton from '@mui/material/IconButton';
import LinearProgress from '@mui/material/LinearProgress';
import MenuItem from '@mui/material/MenuItem';
import Paper from '@mui/material/Paper';
import Stack from '@mui/material/Stack';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import useMediaQuery from '@mui/material/useMediaQuery';
import { useTheme } from '@mui/material/styles';
import {
  completeActivity,
  convertLead,
  createActivity,
  createDeal,
  createLead,
  discardLead,
  loseDeal,
  moveDeal,
  okData,
  updateDeal,
  useGetCrmToday,
  useGetNps,
  useListActivities,
  useListLeads,
  useListPipelines,
  useSearchCustomers,
  useSearchDeals,
  winDeal,
  type ActivityDto,
  type CustomerListItemDto,
  type DealDto,
  type PipelineDto,
} from '@mawi/api-client';
import { DateField, EmptyState, MoneyField, ResponsiveDialog, StatCard, StatusChip } from '@mawi/ui';
import { formatDate, formatMoney, formatPhone, formatTime } from '@mawi/utils';
import { useTranslations } from 'next-intl';
import { useRouter } from 'next/navigation';
import { useEffect, useState } from 'react';
import { ItemPicker, type PickedItem } from '@/features/inventory/ItemPicker';
import { apiMessage } from '@/features/storefront/store';
import { ACTIVITY_TYPES, CATEGORY_TONE, DEAL_TONE, groupByStage, whatsappLink } from './crm';

export type T = ReturnType<typeof useTranslations<'crm'>>;

const localDay = (d: Date) => new Date(d.getTime() - d.getTimezoneOffset() * 60000).toISOString().slice(0, 10);

/** Busca de cliente reaproveitada nos diálogos do CRM. */
export function CustomerSearch({ t, value, onChange }: { t: T; value: CustomerListItemDto | null; onChange: (c: CustomerListItemDto | null) => void }) {
  const [input, setInput] = useState('');
  const [q, setQ] = useState('');
  useEffect(() => {
    const timer = setTimeout(() => setQ(input), 300);
    return () => clearTimeout(timer);
  }, [input]);
  const found = okData(useSearchCustomers({ q: q || undefined, page: 1, pageSize: 10 }, { query: { enabled: q.length >= 2 } }).data)?.items ?? [];
  return (
    <Autocomplete
      value={value}
      onChange={(_, v) => onChange(v)}
      inputValue={input}
      onInputChange={(_, v) => setInput(v)}
      options={value && !found.some((o) => o.id === value.id) ? [value, ...found] : found}
      getOptionLabel={(o) => (o.phone ? `${o.name} · ${formatPhone(o.phone)}` : o.name)}
      isOptionEqualToValue={(a, b) => a.id === b.id}
      filterOptions={(x) => x}
      renderInput={(params) => <TextField {...params} label={t('searchCustomer')} />}
    />
  );
}

/** Nova atividade (tarefa, ligação, nota...) ligada a cliente e/ou negócio. */
export function ActivityDialog({ t, customerId, dealId, onClose, onDone }: { t: T; customerId?: string | null; dealId?: string | null; onClose: () => void; onDone: () => void }) {
  const [form, setForm] = useState({ type: 'Task', title: '', notes: '', due: localDay(new Date()), time: '10:00' });
  const [error, setError] = useState<string | null>(null);
  const save = async () => {
    try {
      await createActivity({
        id: null,
        type: form.type,
        title: form.title,
        notes: form.notes || null,
        dueAt: form.type === 'Note' ? null : new Date(`${form.due}T${form.time}:00`).toISOString(),
        ownerUserId: null,
        customerId: customerId ?? null,
        dealId: dealId ?? null,
        serviceOrderId: null,
      });
      onDone();
    } catch (e) {
      setError(apiMessage(e, t('error')));
    }
  };
  return (
    <ResponsiveDialog open title={t('newActivity')} onClose={onClose} actions={<Button variant="contained" disabled={!form.title.trim()} onClick={() => void save()}>{t('save')}</Button>}>
      <Stack spacing={1.5} sx={{ minWidth: { sm: 420 } }}>
        {error && <Alert severity="error">{error}</Alert>}
        <TextField select label={t('activityType')} value={form.type} onChange={(e) => setForm({ ...form, type: e.target.value })}>
          {ACTIVITY_TYPES.map((x) => (
            <MenuItem key={x} value={x}>
              {t(`activity_${x}`)}
            </MenuItem>
          ))}
        </TextField>
        <TextField label={t('activityTitle')} value={form.title} onChange={(e) => setForm({ ...form, title: e.target.value })} />
        <TextField label={t('notes')} value={form.notes} onChange={(e) => setForm({ ...form, notes: e.target.value })} multiline minRows={2} />
        {form.type !== 'Note' && (
          <Stack direction="row" spacing={1.5}>
            <Box sx={{ flex: 1 }}>
              <DateField label={t('dueAt')} value={form.due} onChange={(v) => setForm({ ...form, due: v })} />
            </Box>
            <TextField type="time" label={t('dueAt')} value={form.time} onChange={(e) => setForm({ ...form, time: e.target.value })} sx={{ width: 130, flexShrink: 0 }} slotProps={{ inputLabel: { shrink: true } }} />
          </Stack>
        )}
      </Stack>
    </ResponsiveDialog>
  );
}

export function ActivityLine({ a, t, onDone }: { a: ActivityDto; t: T; onDone: () => void }) {
  const [busy, setBusy] = useState(false);
  return (
    <Paper variant="outlined" sx={{ p: 1, display: 'flex', gap: 1, alignItems: 'center', flexWrap: 'wrap', opacity: a.doneAt ? 0.6 : 1 }}>
      <StatusChip label={t(`activity_${a.type as 'Task'}`)} tone={a.overdue ? 'danger' : 'neutral'} />
      <Box sx={{ flex: 1, minWidth: 180 }}>
        <Typography noWrap>{a.title}</Typography>
        <Typography variant="body2" color="text.secondary" noWrap>
          {[a.customerName, a.dueAt ? `${formatDate(a.dueAt).slice(0, 5)} ${formatTime(a.dueAt)}` : null, a.outcome].filter(Boolean).join(' · ')}
        </Typography>
      </Box>
      {a.overdue && <StatusChip label={t('overdue')} tone="danger" />}
      {!a.doneAt && (
        <Button size="small" disabled={busy} onClick={async () => { setBusy(true); await completeActivity(a.id, { outcome: null }); setBusy(false); onDone(); }}>
          {t('complete')}
        </Button>
      )}
    </Paper>
  );
}

// ============================================================ Hoje

export function TodayPanel() {
  const t = useTranslations('crm');
  const router = useRouter();
  const query = useGetCrmToday();
  const today = okData(query.data);
  if (!today) return <LinearProgress />;
  const Section = ({ title, children, empty }: { title: string; children: React.ReactNode; empty: boolean }) => (
    <Paper variant="outlined" sx={{ p: 2 }}>
      <Typography variant="subtitle1" fontWeight={700} gutterBottom>
        {title}
      </Typography>
      {empty ? <Typography color="text.secondary">{t('empty')}</Typography> : <Stack spacing={0.75}>{children}</Stack>}
    </Paper>
  );
  const Person = ({ id, name, phone, detail, tone, chip }: { id: string; name: string; phone?: string | null; detail: string; tone?: 'warning' | 'success' | 'neutral'; chip?: string }) => {
    const wa = whatsappLink(phone);
    return (
      <Stack direction="row" spacing={1} sx={{ alignItems: 'center', flexWrap: 'wrap' }} useFlexGap>
        <Box sx={{ flex: 1, minWidth: 180, cursor: 'pointer' }} onClick={() => router.push(`/clientes/${id}`)}>
          <Typography noWrap>{name}</Typography>
          <Typography variant="body2" color="text.secondary" noWrap>
            {detail}
          </Typography>
        </Box>
        {chip && <StatusChip label={chip} tone={tone ?? 'neutral'} />}
        {wa && (
          <Button size="small" href={wa} target="_blank" rel="noreferrer">
            {t('whatsapp')}
          </Button>
        )}
      </Stack>
    );
  };
  return (
    <Box sx={{ display: 'grid', gap: 2, gridTemplateColumns: { xs: '1fr', md: '1fr 1fr' } }}>
      <Section title={t('tasks')} empty={today.tasks.length === 0}>
        {today.tasks.map((a) => (
          <ActivityLine key={a.id} a={a} t={t} onDone={() => void query.refetch()} />
        ))}
      </Section>
      <Section title={t('birthdays')} empty={today.birthdays.length === 0}>
        {today.birthdays.map((b) => (
          <Person key={b.customerId} id={b.customerId} name={b.name} phone={b.phone} detail={formatDate(`${b.birthDate}T12:00:00`).slice(0, 5)} chip={b.today ? t('birthdayToday') : undefined} tone="success" />
        ))}
      </Section>
      <Section title={t('returns')} empty={today.returns.length === 0}>
        {today.returns.map((r) => (
          <Person key={`${r.customerId}-${r.itemName}`} id={r.customerId} name={r.name} phone={r.phone} detail={t('returnDue', { item: r.itemName, date: formatDate(`${r.dueDate}T12:00:00`) })} />
        ))}
      </Section>
      <Section title={t('atRisk')} empty={today.atRisk.length === 0}>
        {today.atRisk.map((r) => (
          <Person key={r.customerId} id={r.customerId} name={r.name} phone={r.phone} detail={t('atRiskLine', { orders: r.orders, total: formatMoney(r.total), days: r.daysSinceLast })} chip={t('class_AtRisk')} tone="warning" />
        ))}
      </Section>
      {today.staleDeals.length > 0 && (
        <Section title={t('staleDeals')} empty={false}>
          {today.staleDeals.map((d) => (
            <Typography key={d.id}>
              {d.title} · {d.stageName} · {formatMoney(d.value)}
            </Typography>
          ))}
        </Section>
      )}
    </Box>
  );
}

// ============================================================ Funil (kanban)

function DealCard({ d, t, onOpen, draggable }: { d: DealDto; t: T; onOpen: () => void; draggable: boolean }) {
  return (
    <Paper
      variant="outlined"
      draggable={draggable}
      onDragStart={(e) => e.dataTransfer.setData('text/plain', d.id)}
      onClick={onOpen}
      sx={{ p: 1.25, cursor: 'pointer' }}
    >
      <Typography fontWeight={600} noWrap>
        {d.title}
      </Typography>
      <Typography variant="body2" color="text.secondary" noWrap>
        {d.customerName}
      </Typography>
      <Stack direction="row" spacing={1} sx={{ mt: 0.5, alignItems: 'center' }}>
        <Typography variant="body2" sx={{ flex: 1 }}>
          {formatMoney(d.value)}
        </Typography>
        {d.overSla && <StatusChip label={t('overSla')} tone="warning" />}
      </Stack>
    </Paper>
  );
}

export function PipelinePanel() {
  const t = useTranslations('crm');
  const theme = useTheme();
  const mobile = useMediaQuery(theme.breakpoints.down('md'));
  const pipelines = okData(useListPipelines().data) ?? [];
  const [pipelineId, setPipelineId] = useState('');
  const pipeline = pipelines.find((p) => p.id === pipelineId) ?? pipelines[0];
  const query = useSearchDeals({ pipelineId: pipeline?.id, status: 'Open' }, { query: { enabled: Boolean(pipeline) } });
  const deals = okData(query.data) ?? [];
  const [editing, setEditing] = useState<DealDto | 'new' | null>(null);
  const [opened, setOpened] = useState<DealDto | null>(null);
  const [error, setError] = useState<string | null>(null);
  if (!pipeline) return <LinearProgress />;
  const groups = groupByStage(deals, pipeline.stages);
  const move = async (dealId: string, stageId: string) => {
    try {
      await moveDeal(dealId, { stageId });
      void query.refetch();
    } catch (e) {
      setError(apiMessage(e, t('error')));
    }
  };

  return (
    <Stack spacing={2}>
      <Stack direction="row" spacing={1} sx={{ alignItems: 'center', flexWrap: 'wrap' }} useFlexGap>
        {pipelines.length > 1 && (
          <TextField select size="small" value={pipeline.id} onChange={(e) => setPipelineId(e.target.value)} sx={{ width: 220 }}>
            {pipelines.map((p) => (
              <MenuItem key={p.id} value={p.id}>
                {p.name}
              </MenuItem>
            ))}
          </TextField>
        )}
        <Typography color="text.secondary" sx={{ flex: 1 }}>
          {t('pipelineTotal', { count: deals.length, value: formatMoney(deals.reduce((s, d) => s + d.value, 0)) })}
        </Typography>
        <Button variant="contained" startIcon={<AddIcon />} onClick={() => setEditing('new')}>
          {t('newDeal')}
        </Button>
      </Stack>
      {error && <Alert severity="error" onClose={() => setError(null)}>{error}</Alert>}

      {mobile ? (
        <Stack spacing={2}>
          {groups.map((g) => {
            const stage = pipeline.stages.find((s) => s.id === g.stageId)!;
            return (
              <Box key={g.stageId}>
                <Typography variant="subtitle2" color="text.secondary">
                  {stage.name} · {g.deals.length} · {formatMoney(g.total)}
                </Typography>
                <Stack spacing={0.75} sx={{ mt: 0.75 }}>
                  {g.deals.map((d) => (
                    <Stack key={d.id} direction="row" spacing={1} sx={{ alignItems: 'center' }}>
                      <Box sx={{ flex: 1, minWidth: 0 }}>
                        <DealCard d={d} t={t} onOpen={() => setOpened(d)} draggable={false} />
                      </Box>
                      <TextField select size="small" label={t('moveTo')} value={d.stageId} onChange={(e) => void move(d.id, e.target.value)} sx={{ width: 130, flexShrink: 0 }}>
                        {pipeline.stages.map((s) => (
                          <MenuItem key={s.id} value={s.id}>
                            {s.name}
                          </MenuItem>
                        ))}
                      </TextField>
                    </Stack>
                  ))}
                </Stack>
              </Box>
            );
          })}
        </Stack>
      ) : (
        <Box sx={{ display: 'flex', gap: 1.5, overflowX: 'auto', pb: 1 }}>
          {groups.map((g) => {
            const stage = pipeline.stages.find((s) => s.id === g.stageId)!;
            return (
              <Paper
                key={g.stageId}
                variant="outlined"
                onDragOver={(e) => e.preventDefault()}
                onDrop={(e) => {
                  const id = e.dataTransfer.getData('text/plain');
                  if (id) void move(id, g.stageId);
                }}
                sx={{ width: 270, flexShrink: 0, p: 1, bgcolor: 'action.hover' }}
              >
                <Typography fontWeight={700}>{stage.name}</Typography>
                <Typography variant="body2" color="text.secondary" gutterBottom>
                  {stage.probability}% · {g.deals.length} · {formatMoney(g.total)}
                </Typography>
                <Stack spacing={1} sx={{ minHeight: 80 }}>
                  {g.deals.map((d) => (
                    <DealCard key={d.id} d={d} t={t} onOpen={() => setOpened(d)} draggable />
                  ))}
                </Stack>
              </Paper>
            );
          })}
        </Box>
      )}

      {editing && <DealDialog t={t} pipeline={pipeline} deal={editing === 'new' ? null : editing} onClose={() => setEditing(null)} onDone={() => { setEditing(null); void query.refetch(); }} />}
      {opened && <DealDetail t={t} pipeline={pipeline} deal={opened} onEdit={() => { setEditing(opened); setOpened(null); }} onClose={() => { setOpened(null); void query.refetch(); }} />}
    </Stack>
  );
}

function DealDialog({ t, pipeline, deal, onClose, onDone }: { t: T; pipeline: PipelineDto; deal: DealDto | null; onClose: () => void; onDone: () => void }) {
  const [customer, setCustomer] = useState<CustomerListItemDto | null>(deal?.customerId ? ({ id: deal.customerId, name: deal.customerName, phone: null } as unknown as CustomerListItemDto) : null);
  const [form, setForm] = useState({ title: deal?.title ?? '', value: deal?.value ?? 0, expected: deal?.expectedCloseDate ?? '', source: deal?.source ?? '', notes: deal?.notes ?? '' });
  const [items, setItems] = useState<{ itemId: string; name: string; quantity: number }[]>(deal?.items.map((i) => ({ itemId: i.itemId, name: i.name, quantity: i.quantity })) ?? []);
  const [picked, setPicked] = useState<PickedItem | null>(null);
  const [error, setError] = useState<string | null>(null);
  const save = async () => {
    const body = {
      id: null,
      pipelineId: pipeline.id,
      stageId: null,
      title: form.title,
      customerId: customer?.id ?? null,
      customerName: customer?.name ?? null,
      value: items.length > 0 ? 0 : form.value,
      ownerUserId: deal?.ownerUserId ?? null,
      source: form.source || null,
      expectedCloseDate: form.expected || null,
      items: items.map((i) => ({ itemId: i.itemId, quantity: i.quantity })),
      notes: form.notes || null,
    };
    try {
      await (deal ? updateDeal(deal.id, body) : createDeal(body));
      onDone();
    } catch (e) {
      setError(apiMessage(e, t('error')));
    }
  };
  return (
    <ResponsiveDialog open title={deal?.title ?? t('newDeal')} onClose={onClose} actions={<Button variant="contained" disabled={!form.title.trim() || !customer} onClick={() => void save()}>{t('save')}</Button>}>
      <Stack spacing={1.5} sx={{ minWidth: { sm: 520 } }}>
        {error && <Alert severity="error">{error}</Alert>}
        <CustomerSearch t={t} value={customer} onChange={setCustomer} />
        <TextField label={t('dealTitle')} value={form.title} onChange={(e) => setForm({ ...form, title: e.target.value })} />
        <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1.5}>
          {items.length === 0 && <MoneyField label={t('value')} value={form.value} onChange={(v) => setForm({ ...form, value: v })} />}
          <DateField label={t('expectedClose')} value={form.expected} onChange={(v) => setForm({ ...form, expected: v })} />
          <TextField label={t('source')} value={form.source} onChange={(e) => setForm({ ...form, source: e.target.value })} />
        </Stack>
        <Typography variant="subtitle2">{t('items')}</Typography>
        {items.map((i, idx) => (
          <Stack key={i.itemId} direction="row" spacing={1} sx={{ alignItems: 'center' }}>
            <Typography sx={{ flex: 1 }}>{i.name}</Typography>
            <TextField size="small" type="number" label={t('quantity')} value={i.quantity} onChange={(e) => setItems(items.map((x, j) => (j === idx ? { ...x, quantity: Math.max(0.001, Number(e.target.value) || 1) } : x)))} sx={{ width: 90 }} />
            <IconButton aria-label={t('cancel')} onClick={() => setItems(items.filter((_, j) => j !== idx))}>
              <DeleteOutlineIcon />
            </IconButton>
          </Stack>
        ))}
        <Stack direction="row" spacing={1} sx={{ alignItems: 'center' }}>
          <Box sx={{ flex: 1 }}>
            <ItemPicker value={picked} onChange={setPicked} label={t('item')} includeServices />
          </Box>
          <Button disabled={!picked} onClick={() => { if (picked && !items.some((i) => i.itemId === picked.id)) setItems([...items, { itemId: picked.id, name: picked.name, quantity: 1 }]); setPicked(null); }}>
            {t('addItem')}
          </Button>
        </Stack>
        <TextField label={t('notes')} value={form.notes} onChange={(e) => setForm({ ...form, notes: e.target.value })} multiline minRows={2} />
      </Stack>
    </ResponsiveDialog>
  );
}

function DealDetail({ t, pipeline, deal, onEdit, onClose }: { t: T; pipeline: PipelineDto; deal: DealDto; onEdit: () => void; onClose: () => void }) {
  const activities = useListActivities({ dealId: deal.id });
  const [action, setAction] = useState('None');
  const [reason, setReason] = useState(pipeline.lossReasons[0] ?? '');
  const [adding, setAdding] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [result, setResult] = useState<DealDto | null>(null);
  const current = result ?? deal;
  const run = async (fn: () => Promise<unknown>) => {
    try {
      const r = okData((await fn()) as { status: 200; data: DealDto; headers: Headers });
      if (r) setResult(r);
      setError(null);
    } catch (e) {
      setError(apiMessage(e, t('error')));
    }
  };
  return (
    <ResponsiveDialog open title={current.title} onClose={onClose}>
      <Stack spacing={1.5} sx={{ minWidth: { sm: 520 } }}>
        {error && <Alert severity="error">{error}</Alert>}
        <Stack direction="row" spacing={1} sx={{ alignItems: 'center' }}>
          <StatusChip label={t(`status_${current.status as 'Open'}`)} tone={DEAL_TONE[current.status] ?? 'neutral'} />
          <Typography sx={{ flex: 1 }}>
            {current.customerName} · {formatMoney(current.value)} · {current.stageName}
          </Typography>
          {current.status === 'Open' && <Button onClick={onEdit}>{t('open')}</Button>}
        </Stack>
        {current.generatedType && current.generatedNumber != null && (
          <Alert severity="success">{t(`generated_${current.generatedType as 'Quote'}`, { number: current.generatedNumber })}</Alert>
        )}
        {current.items.map((i) => (
          <Typography key={i.itemId} variant="body2">
            {i.quantity} × {i.name} · {formatMoney(i.unitPrice)}
          </Typography>
        ))}
        {current.status === 'Open' && (
          <>
            <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1}>
              <TextField select size="small" label={t('winAction')} value={action} onChange={(e) => setAction(e.target.value)} sx={{ minWidth: 220 }}>
                {['None', 'ServiceOrder', 'Quote'].map((a) => (
                  <MenuItem key={a} value={a}>
                    {t(`action_${a as 'None'}`)}
                  </MenuItem>
                ))}
              </TextField>
              <Button variant="contained" color="success" onClick={() => void run(() => winDeal(current.id, { action }))}>
                {t('win')}
              </Button>
            </Stack>
            <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1}>
              <TextField select size="small" label={t('lossReason')} value={reason} onChange={(e) => setReason(e.target.value)} sx={{ minWidth: 220 }}>
                {pipeline.lossReasons.map((r) => (
                  <MenuItem key={r} value={r}>
                    {r}
                  </MenuItem>
                ))}
              </TextField>
              <Button color="error" disabled={!reason} onClick={() => void run(() => loseDeal(current.id, { reason }))}>
                {t('lose')}
              </Button>
            </Stack>
          </>
        )}
        <Stack direction="row" sx={{ alignItems: 'center' }}>
          <Typography variant="subtitle2" sx={{ flex: 1 }}>
            {t('openActivities')}
          </Typography>
          <Button size="small" startIcon={<AddIcon />} onClick={() => setAdding(true)}>
            {t('newActivity')}
          </Button>
        </Stack>
        {(okData(activities.data) ?? []).map((a) => (
          <ActivityLine key={a.id} a={a} t={t} onDone={() => void activities.refetch()} />
        ))}
        <Typography variant="subtitle2">{t('history')}</Typography>
        {current.history.map((h, i) => (
          <Typography key={i} variant="body2" color="text.secondary">
            {formatDate(h.at).slice(0, 5)} {formatTime(h.at)} · {h.text}
          </Typography>
        ))}
      </Stack>
      {adding && <ActivityDialog t={t} customerId={current.customerId} dealId={current.id} onClose={() => setAdding(false)} onDone={() => { setAdding(false); void activities.refetch(); }} />}
    </ResponsiveDialog>
  );
}

// ============================================================ Contatos (leads)

export function LeadsPanel({ formUrl }: { formUrl: string | null }) {
  const t = useTranslations('crm');
  const [status, setStatus] = useState('New');
  const query = useListLeads({ status });
  const leads = okData(query.data) ?? [];
  const [creating, setCreating] = useState(false);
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
      <Stack direction="row" spacing={1} sx={{ alignItems: 'center', flexWrap: 'wrap' }} useFlexGap>
        <TextField select size="small" value={status} onChange={(e) => setStatus(e.target.value)} sx={{ width: 180 }}>
          {['New', 'Converted', 'Discarded'].map((s) => (
            <MenuItem key={s} value={s}>
              {t(`leadStatus_${s as 'New'}`)}
            </MenuItem>
          ))}
        </TextField>
        {formUrl && (
          <Typography variant="body2" color="text.secondary" sx={{ flex: 1 }}>
            {t('publicForm', { url: formUrl })}
          </Typography>
        )}
        <Button variant="contained" startIcon={<AddIcon />} onClick={() => setCreating(true)}>
          {t('newLead')}
        </Button>
      </Stack>
      {error && <Alert severity="error">{error}</Alert>}
      {leads.length === 0 && <EmptyState title={t('leadsEmpty')} />}
      {leads.map((l) => {
        const wa = whatsappLink(l.phone);
        return (
          <Paper key={l.id} variant="outlined" sx={{ p: 1.25, display: 'flex', gap: 1.5, alignItems: 'center', flexWrap: 'wrap' }}>
            <Box sx={{ flex: 1, minWidth: 220 }}>
              <Typography fontWeight={600}>
                {l.name}
                {l.company ? ` · ${l.company}` : ''}
              </Typography>
              <Typography variant="body2" color="text.secondary">
                {[l.phone ? formatPhone(l.phone) : null, l.email, l.source, l.utmCampaign, t('receivedAt', { date: formatDate(l.receivedAt) })].filter(Boolean).join(' · ')}
              </Typography>
              {l.message && <Typography variant="body2">{l.message}</Typography>}
            </Box>
            {wa && (
              <Button size="small" href={wa} target="_blank" rel="noreferrer">
                {t('whatsapp')}
              </Button>
            )}
            {l.status === 'New' && (
              <>
                <Button size="small" variant="contained" onClick={() => void run(() => convertLead(l.id, { createDeal: true, pipelineId: null, dealTitle: null, value: 0 }))}>
                  {t('convert')}
                </Button>
                <Button size="small" color="error" onClick={() => void run(() => discardLead(l.id))}>
                  {t('discard')}
                </Button>
              </>
            )}
          </Paper>
        );
      })}
      {creating && <LeadDialog t={t} onClose={() => setCreating(false)} onDone={() => { setCreating(false); void query.refetch(); }} />}
    </Stack>
  );
}

function LeadDialog({ t, onClose, onDone }: { t: T; onClose: () => void; onDone: () => void }) {
  const [form, setForm] = useState({ name: '', phone: '', email: '', company: '', source: 'whatsapp', message: '' });
  const [error, setError] = useState<string | null>(null);
  const save = async () => {
    try {
      await createLead({ name: form.name, phone: form.phone || null, email: form.email || null, company: form.company || null, source: form.source, message: form.message || null });
      onDone();
    } catch (e) {
      setError(apiMessage(e, t('error')));
    }
  };
  return (
    <ResponsiveDialog open title={t('newLead')} onClose={onClose} actions={<Button variant="contained" disabled={!form.name.trim() || (!form.phone && !form.email)} onClick={() => void save()}>{t('save')}</Button>}>
      <Stack spacing={1.5} sx={{ minWidth: { sm: 420 } }}>
        {error && <Alert severity="error">{error}</Alert>}
        <TextField label={t('leadName')} value={form.name} onChange={(e) => setForm({ ...form, name: e.target.value })} />
        <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1.5}>
          <TextField label={t('phone')} value={form.phone} onChange={(e) => setForm({ ...form, phone: e.target.value })} />
          <TextField label={t('email')} value={form.email} onChange={(e) => setForm({ ...form, email: e.target.value })} />
        </Stack>
        <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1.5}>
          <TextField label={t('company')} value={form.company} onChange={(e) => setForm({ ...form, company: e.target.value })} />
          <TextField label={t('source')} value={form.source} onChange={(e) => setForm({ ...form, source: e.target.value })} />
        </Stack>
        <TextField label={t('message')} value={form.message} onChange={(e) => setForm({ ...form, message: e.target.value })} multiline minRows={2} />
      </Stack>
    </ResponsiveDialog>
  );
}

// ============================================================ NPS

export function NpsPanel() {
  const t = useTranslations('crm');
  const today = localDay(new Date());
  const [from, setFrom] = useState(localDay(new Date(Date.now() - 30 * 86400000)));
  const [to, setTo] = useState(today);
  const nps = okData(useGetNps({ from, to }).data);
  return (
    <Stack spacing={2}>
      <Stack direction="row" spacing={1.5}>
        <Box sx={{ width: 170 }}>
          <DateField label={t('periodFrom')} value={from} onChange={setFrom} size="small" />
        </Box>
        <Box sx={{ width: 170 }}>
          <DateField label={t('periodTo')} value={to} onChange={setTo} size="small" />
        </Box>
      </Stack>
      {nps && (
        <>
          <Box sx={{ display: 'grid', gap: 1.5, gridTemplateColumns: { xs: '1fr 1fr', md: 'repeat(4, 1fr)' } }}>
            <StatCard label={t('npsScore')} value={String(nps.score)} hint={t('responses', { count: nps.responses, rate: nps.responseRate })} />
            <StatCard label={t('promoters')} value={String(nps.promoters)} />
            <StatCard label={t('passives')} value={String(nps.passives)} />
            <StatCard label={t('detractors')} value={String(nps.detractors)} />
          </Box>
          {nps.items.map((r) => (
            <Paper key={r.id} variant="outlined" sx={{ p: 1.25, display: 'flex', gap: 1.5, alignItems: 'center', flexWrap: 'wrap' }}>
              <Typography fontWeight={700} sx={{ width: 32 }}>
                {r.score}
              </Typography>
              <StatusChip label={t(`category_${r.category as 'Promoter'}`)} tone={CATEGORY_TONE[r.category] ?? 'neutral'} />
              <Box sx={{ flex: 1, minWidth: 180 }}>
                <Typography>{r.customerName}</Typography>
                {r.comment && (
                  <Typography variant="body2" color="text.secondary">
                    {r.comment}
                  </Typography>
                )}
              </Box>
              <Typography variant="body2" color="text.secondary">
                {formatDate(r.answeredAt)}
              </Typography>
            </Paper>
          ))}
        </>
      )}
    </Stack>
  );
}

