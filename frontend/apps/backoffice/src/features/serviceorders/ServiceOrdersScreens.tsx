'use client';

import AddIcon from '@mui/icons-material/Add';
import Alert from '@mui/material/Alert';
import Autocomplete from '@mui/material/Autocomplete';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Checkbox from '@mui/material/Checkbox';
import FormControlLabel from '@mui/material/FormControlLabel';
import MenuItem from '@mui/material/MenuItem';
import Paper from '@mui/material/Paper';
import Stack from '@mui/material/Stack';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import {
  addCustomerAsset,
  createServiceOrderType,
  okData,
  openServiceOrder,
  updateServiceOrderType,
  useGetCustomer,
  useListAssetTypes,
  useListServiceOrderTypes,
  useSearchCustomers,
  useSearchServiceOrders,
  type CustomerListItemDto,
  type ServiceOrderSummaryDto,
  type ServiceOrderTypeDto,
} from '@orbe/api-client';
import { DateField, EmptyState, PhoneField, ResponsiveDialog, SearchField, StatusChip } from '@orbe/ui';
import { formatDate, formatMoney, formatPhone } from '@orbe/utils';
import { useTranslations } from 'next-intl';
import { useRouter } from 'next/navigation';
import { useEffect, useState } from 'react';
import { apiMessage } from '@/features/storefront/store';
import { dueState, STATUS_TONE, BOARD_COLUMNS, PRIORITIES } from './serviceOrders';

type T = ReturnType<typeof useTranslations<'serviceOrders'>>;

const DUE_TONE = { overdue: 'danger', today: 'warning', later: 'neutral', none: 'neutral' } as const;

function DueChip({ dueAt, status, t }: { dueAt: string | null; status: string; t: T }) {
  const state = dueState(dueAt, status, new Date());
  if (state === 'none') return null;
  const label = state === 'overdue' ? t('overdue') : state === 'today' ? t('dueToday') : formatDate(dueAt!).slice(0, 5);
  return <StatusChip label={label} tone={DUE_TONE[state]} />;
}

function OrderCard({ o, t, onOpen }: { o: ServiceOrderSummaryDto; t: T; onOpen: () => void }) {
  return (
    <Paper variant="outlined" onClick={onOpen} sx={{ p: 1.25, cursor: 'pointer' }}>
      <Stack direction="row" spacing={1} sx={{ alignItems: 'center', mb: 0.5 }}>
        <Typography fontWeight={700}>{t('number', { number: o.number })}</Typography>
        <Box sx={{ flex: 1 }} />
        <DueChip dueAt={o.dueAt} status={o.status} t={t} />
      </Stack>
      <Typography noWrap>{o.customerName}</Typography>
      {o.assetLabel && (
        <Typography variant="body2" color="text.secondary" noWrap>
          {o.assetLabel}
        </Typography>
      )}
      <Stack direction="row" spacing={1} sx={{ mt: 0.5, alignItems: 'center' }}>
        <Typography variant="body2" color="text.secondary" noWrap sx={{ flex: 1 }}>
          {o.typeName}
        </Typography>
        {o.isWarranty && <StatusChip label={t('warrantyChip')} tone="info" />}
        {o.partsArrived && <StatusChip label={t('partsArrivedChip')} tone="success" />}
        {o.priority !== 'Normal' && <StatusChip label={t(`priority_${o.priority as 'Low'}`)} tone={o.priority === 'Urgent' || o.priority === 'High' ? 'warning' : 'neutral'} />}
        {o.total > 0 && <Typography variant="body2">{formatMoney(o.total)}</Typography>}
      </Stack>
    </Paper>
  );
}

/** Quadro (kanban por etapa) e lista de OS (F10-FE-01): prazo colorido, busca por número/cliente/placa/IMEI. */
export function ServiceOrdersBoard({ view }: { view: 'board' | 'list' }) {
  const t = useTranslations('serviceOrders');
  const router = useRouter();
  const [q, setQ] = useState('');
  const [creating, setCreating] = useState(false);
  const query = useSearchServiceOrders({ q: q || undefined });
  const orders = okData(query.data) ?? [];
  const open = (id: string) => router.push(`/ordens-servico/${id}`);

  return (
    <Stack spacing={2}>
      <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1} sx={{ alignItems: { sm: 'center' } }}>
        <Box sx={{ flex: 1 }}>
          <SearchField value={q} onChange={setQ} placeholder={t('search')} />
        </Box>
        <Button variant="contained" startIcon={<AddIcon />} onClick={() => setCreating(true)} sx={{ flexShrink: 0 }}>
          {t('newOrder')}
        </Button>
      </Stack>

      {orders.length === 0 && !query.isLoading && <EmptyState title={t('empty')} />}

      {view === 'board' && orders.length > 0 && (
        <Box sx={{ display: 'flex', gap: 1.5, overflowX: 'auto', pb: 1 }}>
          {BOARD_COLUMNS.map((status) => {
            const column = orders.filter((o) => o.status === status);
            return (
              <Box key={status} sx={{ width: 260, flexShrink: 0 }}>
                <Stack direction="row" spacing={1} sx={{ alignItems: 'center', mb: 1 }}>
                  <StatusChip label={t(`status_${status}`)} tone={STATUS_TONE[status]} />
                  <Typography variant="body2" color="text.secondary">
                    {column.length}
                  </Typography>
                </Stack>
                <Stack spacing={1}>
                  {column.map((o) => (
                    <OrderCard key={o.id} o={o} t={t} onOpen={() => open(o.id)} />
                  ))}
                </Stack>
              </Box>
            );
          })}
        </Box>
      )}

      {view === 'list' && orders.length > 0 && (
        <Stack spacing={0.75}>
          {orders.map((o) => (
            <Paper key={o.id} variant="outlined" onClick={() => open(o.id)} sx={{ p: 1.25, display: 'flex', gap: 1.5, alignItems: 'center', flexWrap: 'wrap', cursor: 'pointer' }}>
              <Typography fontWeight={700} sx={{ width: 80 }}>
                {t('number', { number: o.number })}
              </Typography>
              <Box sx={{ flex: 1, minWidth: 180 }}>
                <Typography noWrap>{o.customerName}</Typography>
                <Typography variant="body2" color="text.secondary" noWrap>
                  {[o.assetLabel, o.typeName].filter(Boolean).join(' · ')}
                </Typography>
              </Box>
              <DueChip dueAt={o.dueAt} status={o.status} t={t} />
              <StatusChip label={t(`status_${o.status as 'Open'}`)} tone={STATUS_TONE[o.status] ?? 'neutral'} />
              <Typography sx={{ width: 100, textAlign: 'right' }}>{formatMoney(o.total)}</Typography>
            </Paper>
          ))}
        </Stack>
      )}

      <NewServiceOrderDialog open={creating} t={t} onClose={() => setCreating(false)} onCreated={(id) => open(id)} />
    </Stack>
  );
}

/**
 * Nova OS (F10-FE-02): busca do cliente por nome/telefone/placa/IMEI (ou cadastro rápido), ativo com histórico,
 * relato, tipo, prioridade e prazo.
 */
function NewServiceOrderDialog({ open, t, onClose, onCreated }: { open: boolean; t: T; onClose: () => void; onCreated: (id: string) => void }) {
  const types = (okData(useListServiceOrderTypes({ query: { enabled: open } }).data) ?? []).filter((x) => x.isActive);
  const assetTypes = (okData(useListAssetTypes({ query: { enabled: open } }).data) ?? []).filter((x) => x.isActive);
  const defaultType = types.find((x) => x.requiresApproval) ?? types[0];
  const [input, setInput] = useState('');
  const [q, setQ] = useState('');
  useEffect(() => {
    const timer = setTimeout(() => setQ(input), 300);
    return () => clearTimeout(timer);
  }, [input]);
  const found = okData(useSearchCustomers({ q: q || undefined, page: 1, pageSize: 10 }, { query: { enabled: open && q.length >= 2 } }).data)?.items ?? [];
  const [customer, setCustomer] = useState<CustomerListItemDto | null>(null);
  const detail = useGetCustomer(customer?.id ?? '', { query: { enabled: Boolean(customer) } });
  const assets = (okData(detail.data)?.assets ?? []).filter((a) => a.isActive);
  const [assetId, setAssetId] = useState('');
  const history = okData(useSearchServiceOrders({ assetId }, { query: { enabled: Boolean(assetId) } }).data) ?? [];
  const [newAsset, setNewAsset] = useState<{ type: string; name: string; identifier: string } | null>(null);
  const [form, setForm] = useState({ name: '', phone: '', typeId: '', report: '', priority: 'Normal', due: '' });
  const [error, setError] = useState<string | null>(null);
  const [sending, setSending] = useState(false);

  const identifierKey = (code: string) => {
    const fields = assetTypes.find((x) => x.code === code)?.fields ?? [];
    return ['plate', 'serial', 'imei'].find((k) => fields.some((f) => f.key === k)) ?? null;
  };

  const submit = async () => {
    setSending(true);
    try {
      let asset = assetId || null;
      if (customer && newAsset?.name.trim()) {
        const key = identifierKey(newAsset.type);
        const created = okData(await addCustomerAsset(customer.id, { assetType: newAsset.type, name: newAsset.name.trim(), fields: key && newAsset.identifier.trim() ? { [key]: newAsset.identifier.trim() } : {}, isActive: true }));
        asset = typeof created === 'string' ? created : asset;
      }
      const os = okData(
        await openServiceOrder({
          typeId: form.typeId || defaultType?.id || null,
          customerId: customer?.id ?? null,
          customerName: customer ? null : form.name,
          customerPhone: customer ? null : form.phone,
          assetId: asset,
          report: form.report,
          priority: form.priority,
          dueAt: form.due ? new Date(`${form.due}T18:00:00`).toISOString() : null,
          technicianUserId: null,
        }),
      );
      if (os) onCreated(os.id);
    } catch (e) {
      setError(apiMessage(e, t('error')));
    } finally {
      setSending(false);
    }
  };

  const ready = form.report.trim().length > 0 && (customer ? true : form.name.trim().length > 1 && form.phone.replace(/\D/g, '').length >= 10);

  return (
    <ResponsiveDialog
      open={open}
      title={t('newOrder')}
      onClose={onClose}
      actions={
        <Button variant="contained" disabled={!ready || sending} onClick={() => void submit()}>
          {t('open')}
        </Button>
      }
    >
      <Stack spacing={1.5} sx={{ minWidth: { sm: 480 } }}>
        {error && <Alert severity="error">{error}</Alert>}
        <Autocomplete
          value={customer}
          onChange={(_, v) => {
            setCustomer(v);
            setAssetId('');
            setNewAsset(null);
          }}
          inputValue={input}
          onInputChange={(_, v) => setInput(v)}
          options={customer && !found.some((o) => o.id === customer.id) ? [customer, ...found] : found}
          getOptionLabel={(o) => (o.phone ? `${o.name} · ${formatPhone(o.phone)}` : o.name)}
          isOptionEqualToValue={(a, b) => a.id === b.id}
          filterOptions={(x) => x}
          noOptionsText={q.length < 2 ? t('customerHint') : t('noCustomer')}
          renderInput={(params) => <TextField {...params} label={t('searchCustomer')} />}
        />
        {!customer && (
          <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1.5}>
            <TextField label={t('quickName')} value={form.name} onChange={(e) => setForm({ ...form, name: e.target.value })} sx={{ flex: 1, minWidth: 180 }} />
            <Box sx={{ width: { sm: 190 }, flexShrink: 0 }}>
              <PhoneField label={t('phone')} value={form.phone} onChange={(v) => setForm({ ...form, phone: v })} />
            </Box>
          </Stack>
        )}
        {customer && (
          <Stack spacing={1}>
            <TextField
              select
              label={t('asset')}
              value={newAsset ? '__new' : assetId}
              onChange={(e) => {
                if (e.target.value === '__new') {
                  setAssetId('');
                  setNewAsset({ type: assetTypes[0]?.code ?? 'generic', name: '', identifier: '' });
                } else {
                  setNewAsset(null);
                  setAssetId(e.target.value);
                }
              }}
              slotProps={{ select: { displayEmpty: true }, inputLabel: { shrink: true } }}
            >
              <MenuItem value="">{t('noAsset')}</MenuItem>
              {assets.map((a) => (
                <MenuItem key={a.id} value={a.id}>
                  {[a.name, a.fields.plate ?? a.fields.serial ?? a.fields.imei].filter(Boolean).join(' · ')}
                </MenuItem>
              ))}
              <MenuItem value="__new">{t('newAsset')}</MenuItem>
            </TextField>
            {assetId && (
              <Typography variant="body2" color="text.secondary">
                {t('assetHistory', { count: history.length })}
                {history.length > 0 && `: ${history.slice(0, 5).map((h) => `${t('number', { number: h.number })} (${t(`status_${h.status as 'Open'}`)})`).join(', ')}`}
              </Typography>
            )}
            {newAsset && (
              <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1.5}>
                <TextField select label={t('assetType')} value={newAsset.type} onChange={(e) => setNewAsset({ ...newAsset, type: e.target.value })} sx={{ width: { sm: 150 }, flexShrink: 0 }}>
                  {assetTypes.map((x) => (
                    <MenuItem key={x.code} value={x.code}>
                      {x.name}
                    </MenuItem>
                  ))}
                </TextField>
                <TextField label={t('assetName')} value={newAsset.name} onChange={(e) => setNewAsset({ ...newAsset, name: e.target.value })} sx={{ flex: 1, minWidth: 160 }} />
                {identifierKey(newAsset.type) && (
                  <TextField label={t('assetIdentifier')} value={newAsset.identifier} onChange={(e) => setNewAsset({ ...newAsset, identifier: e.target.value })} sx={{ width: { sm: 160 }, flexShrink: 0 }} />
                )}
              </Stack>
            )}
          </Stack>
        )}
        <TextField label={t('report')} value={form.report} onChange={(e) => setForm({ ...form, report: e.target.value })} multiline minRows={3} slotProps={{ htmlInput: { maxLength: 2000 } }} />
        <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1.5}>
          {types.length > 0 && (
            <TextField select label={t('type')} value={form.typeId || defaultType!.id} onChange={(e) => setForm({ ...form, typeId: e.target.value })} sx={{ flex: 1, minWidth: 160 }}>
              {types.map((x) => (
                <MenuItem key={x.id} value={x.id}>
                  {x.name}
                </MenuItem>
              ))}
            </TextField>
          )}
          <TextField select label={t('priority')} value={form.priority} onChange={(e) => setForm({ ...form, priority: e.target.value })} sx={{ width: { sm: 140 }, flexShrink: 0 }}>
            {PRIORITIES.map((p) => (
              <MenuItem key={p} value={p}>
                {t(`priority_${p}`)}
              </MenuItem>
            ))}
          </TextField>
          <Box sx={{ width: { sm: 170 }, flexShrink: 0 }}>
            <DateField label={t('dueAt')} value={form.due} onChange={(v) => setForm({ ...form, due: v })} />
          </Box>
        </Stack>
      </Stack>
    </ResponsiveDialog>
  );
}

/** Tipos de OS (F10-FE-05): aprovação obrigatória, prazo e garantia padrão. */
export function ServiceOrderTypesPanel() {
  const t = useTranslations('serviceOrders');
  const query = useListServiceOrderTypes();
  const types = okData(query.data) ?? [];
  const [editing, setEditing] = useState<ServiceOrderTypeDto | 'new' | null>(null);

  return (
    <Stack spacing={1.5}>
      <Box>
        <Button variant="contained" startIcon={<AddIcon />} onClick={() => setEditing('new')}>
          {t('newType')}
        </Button>
      </Box>
      {types.length === 0 && <EmptyState title={t('typesEmpty')} />}
      {types.map((x) => (
        <Paper key={x.id} variant="outlined" onClick={() => setEditing(x)} sx={{ p: 1.25, display: 'flex', gap: 1.5, alignItems: 'center', flexWrap: 'wrap', cursor: 'pointer', opacity: x.isActive ? 1 : 0.5 }}>
          <Typography fontWeight={600} sx={{ flex: 1, minWidth: 160 }}>
            {x.name}
          </Typography>
          {!x.requiresApproval && <StatusChip label={t('noApproval')} tone="info" />}
          <Typography variant="body2" color="text.secondary">
            {t('defaultDueDays')}: {x.defaultDueDays} · {t('warrantyDays')}: {x.warrantyDays}
          </Typography>
          {!x.isActive && <StatusChip label={t('inactive')} />}
        </Paper>
      ))}
      {editing && <TypeDialog type={editing === 'new' ? null : editing} t={t} onClose={() => setEditing(null)} onDone={() => { setEditing(null); void query.refetch(); }} />}
    </Stack>
  );
}

function TypeDialog({ type, t, onClose, onDone }: { type: ServiceOrderTypeDto | null; t: T; onClose: () => void; onDone: () => void }) {
  const [form, setForm] = useState({ name: type?.name ?? '', requiresApproval: type?.requiresApproval ?? true, defaultDueDays: type?.defaultDueDays ?? 3, warrantyDays: type?.warrantyDays ?? 90, isActive: type?.isActive ?? true });
  const [error, setError] = useState<string | null>(null);
  const save = async () => {
    try {
      const body = { id: null, ...form };
      await (type ? updateServiceOrderType(type.id, body) : createServiceOrderType(body));
      onDone();
    } catch (e) {
      setError(apiMessage(e, t('error')));
    }
  };
  return (
    <ResponsiveDialog
      open
      title={type?.name ?? t('newType')}
      onClose={onClose}
      actions={
        <Button variant="contained" disabled={!form.name.trim()} onClick={() => void save()}>
          {t('save')}
        </Button>
      }
    >
      <Stack spacing={1.5} sx={{ minWidth: { sm: 420 } }}>
        {error && <Alert severity="error">{error}</Alert>}
        <TextField label={t('typeName')} value={form.name} onChange={(e) => setForm({ ...form, name: e.target.value })} />
        <FormControlLabel control={<Checkbox checked={form.requiresApproval} onChange={(e) => setForm({ ...form, requiresApproval: e.target.checked })} />} label={t('requiresApproval')} />
        <Stack direction="row" spacing={1.5}>
          <TextField type="number" label={t('defaultDueDays')} value={form.defaultDueDays} onChange={(e) => setForm({ ...form, defaultDueDays: Math.max(0, Number(e.target.value) || 0) })} />
          <TextField type="number" label={t('warrantyDays')} value={form.warrantyDays} onChange={(e) => setForm({ ...form, warrantyDays: Math.max(0, Number(e.target.value) || 0) })} />
        </Stack>
        {type && <FormControlLabel control={<Checkbox checked={form.isActive} onChange={(e) => setForm({ ...form, isActive: e.target.checked })} />} label={t('active')} />}
      </Stack>
    </ResponsiveDialog>
  );
}
