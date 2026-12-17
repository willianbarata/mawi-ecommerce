'use client';

import AddIcon from '@mui/icons-material/Add';
import DeleteOutlineIcon from '@mui/icons-material/DeleteOutline';
import Alert from '@mui/material/Alert';
import Autocomplete from '@mui/material/Autocomplete';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Checkbox from '@mui/material/Checkbox';
import FormControlLabel from '@mui/material/FormControlLabel';
import IconButton from '@mui/material/IconButton';
import MenuItem from '@mui/material/MenuItem';
import Paper from '@mui/material/Paper';
import Stack from '@mui/material/Stack';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import {
  createChecklistTemplate,
  createMaintenanceContract,
  generateContractServiceOrders,
  okData,
  sendServiceOrderStorageNotices,
  updateChecklistTemplate,
  updateMaintenanceContract,
  updateServiceOrdersSettings,
  useGetServiceOrdersSettings,
  useListChecklistTemplates,
  useListMaintenanceContracts,
  useListServiceOrderTypes,
  useSearchCustomers,
  type ChecklistTemplateDto,
  type CustomerListItemDto,
  type MaintenanceContractDto,
} from '@mawi/api-client';
import { DateField, EmptyState, MoneyField, ResponsiveDialog, StatusChip } from '@mawi/ui';
import { formatDate, formatMoney, formatPhone } from '@mawi/utils';
import { useTranslations } from 'next-intl';
import { useEffect, useState } from 'react';
import { apiMessage } from '@/features/storefront/store';
import { FIELD_TYPES, fieldKey } from './serviceOrders';

type T = ReturnType<typeof useTranslations<'serviceOrders'>>;

// ============================================================ Modelos de checklist (F10-FE-05)

export function ChecklistTemplatesPanel() {
  const t = useTranslations('serviceOrders');
  const query = useListChecklistTemplates();
  const templates = okData(query.data) ?? [];
  const types = okData(useListServiceOrderTypes().data) ?? [];
  const [editing, setEditing] = useState<ChecklistTemplateDto | 'new' | null>(null);
  return (
    <Stack spacing={1.5}>
      <Box>
        <Button variant="contained" startIcon={<AddIcon />} onClick={() => setEditing('new')}>
          {t('newChecklist')}
        </Button>
      </Box>
      {templates.length === 0 && <EmptyState title={t('checklistsEmpty')} />}
      {templates.map((x) => (
        <Paper key={x.id} variant="outlined" onClick={() => setEditing(x)} sx={{ p: 1.25, display: 'flex', gap: 1.5, alignItems: 'center', flexWrap: 'wrap', cursor: 'pointer', opacity: x.isActive ? 1 : 0.5 }}>
          <StatusChip label={t(`stage_${x.stage as 'Entry'}`)} tone={x.stage === 'Entry' ? 'info' : 'success'} />
          <Typography fontWeight={600} sx={{ flex: 1, minWidth: 160 }}>
            {x.name}
          </Typography>
          <Typography variant="body2" color="text.secondary">
            {x.fields.length} {t('fields').toLowerCase()} · {x.typeIds.length === 0 ? t('allTypes') : types.filter((ty) => x.typeIds.includes(ty.id)).map((ty) => ty.name).join(', ')}
          </Typography>
        </Paper>
      ))}
      {editing && <TemplateDialog template={editing === 'new' ? null : editing} t={t} onClose={() => setEditing(null)} onDone={() => { setEditing(null); void query.refetch(); }} />}
    </Stack>
  );
}

type FieldDraft = { key: string; label: string; type: string; required: boolean };

function TemplateDialog({ template, t, onClose, onDone }: { template: ChecklistTemplateDto | null; t: T; onClose: () => void; onDone: () => void }) {
  const types = (okData(useListServiceOrderTypes().data) ?? []).filter((x) => x.isActive);
  const [name, setName] = useState(template?.name ?? '');
  const [stage, setStage] = useState(template?.stage ?? 'Entry');
  const [typeIds, setTypeIds] = useState<string[]>(template?.typeIds ?? []);
  const [active, setActive] = useState(template?.isActive ?? true);
  const [fields, setFields] = useState<FieldDraft[]>(template?.fields.map((f) => ({ ...f })) ?? [{ key: '', label: '', type: 'YesNo', required: true }]);
  const [error, setError] = useState<string | null>(null);
  const set = (i: number, patch: Partial<FieldDraft>) => setFields((list) => list.map((f, j) => (j === i ? { ...f, ...patch } : f)));

  const save = async () => {
    const used = new Set<string>();
    const body = {
      id: null,
      name,
      stage,
      typeIds,
      isActive: active,
      fields: fields.filter((f) => f.label.trim()).map((f) => {
        const key = f.key || fieldKey(f.label, used);
        used.add(key);
        return { key, label: f.label.trim(), type: f.type, required: f.required };
      }),
    };
    try {
      await (template ? updateChecklistTemplate(template.id, body) : createChecklistTemplate(body));
      onDone();
    } catch (e) {
      setError(apiMessage(e, t('error')));
    }
  };

  return (
    <ResponsiveDialog
      open
      title={template?.name ?? t('newChecklist')}
      onClose={onClose}
      actions={
        <Button variant="contained" disabled={!name.trim() || !fields.some((f) => f.label.trim())} onClick={() => void save()}>
          {t('save')}
        </Button>
      }
    >
      <Stack spacing={1.5} sx={{ minWidth: { sm: 560 } }}>
        {error && <Alert severity="error">{error}</Alert>}
        <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1.5}>
          <TextField label={t('templateName')} value={name} onChange={(e) => setName(e.target.value)} sx={{ flex: 1, minWidth: 200 }} />
          <TextField select label={t('stage')} value={stage} onChange={(e) => setStage(e.target.value)} sx={{ width: { sm: 150 }, flexShrink: 0 }}>
            <MenuItem value="Entry">{t('stage_Entry')}</MenuItem>
            <MenuItem value="Exit">{t('stage_Exit')}</MenuItem>
          </TextField>
        </Stack>
        <Autocomplete
          multiple
          options={types.map((x) => x.id)}
          value={typeIds}
          onChange={(_, v) => setTypeIds(v)}
          getOptionLabel={(id) => types.find((x) => x.id === id)?.name ?? ''}
          renderInput={(params) => <TextField {...params} label={t('type')} placeholder={typeIds.length === 0 ? t('allTypes') : undefined} />}
        />
        <Typography variant="subtitle2">{t('fields')}</Typography>
        {fields.map((f, i) => (
          <Stack key={i} direction={{ xs: 'column', sm: 'row' }} spacing={1} sx={{ alignItems: { sm: 'center' } }}>
            <TextField size="small" label={t('fieldLabel')} value={f.label} onChange={(e) => set(i, { label: e.target.value })} sx={{ flex: 1, minWidth: 180 }} />
            <TextField size="small" select label={t('fieldType')} value={f.type} onChange={(e) => set(i, { type: e.target.value })} sx={{ width: { sm: 170 }, flexShrink: 0 }}>
              {FIELD_TYPES.map((ty) => (
                <MenuItem key={ty} value={ty}>
                  {t(`type_${ty}`)}
                </MenuItem>
              ))}
            </TextField>
            <FormControlLabel sx={{ flexShrink: 0 }} control={<Checkbox checked={f.required} onChange={(e) => set(i, { required: e.target.checked })} />} label={t('fieldRequired')} />
            <IconButton aria-label={t('remove')} onClick={() => setFields((list) => list.filter((_, j) => j !== i))}>
              <DeleteOutlineIcon />
            </IconButton>
          </Stack>
        ))}
        <Box>
          <Button startIcon={<AddIcon />} onClick={() => setFields((list) => [...list, { key: '', label: '', type: 'YesNo', required: false }])}>
            {t('addField')}
          </Button>
        </Box>
        {template && <FormControlLabel control={<Checkbox checked={active} onChange={(e) => setActive(e.target.checked)} />} label={t('active')} />}
      </Stack>
    </ResponsiveDialog>
  );
}

// ============================================================ Contratos (F10-FE-07)

export function ContractsPanel() {
  const t = useTranslations('serviceOrders');
  const query = useListMaintenanceContracts();
  const contracts = okData(query.data) ?? [];
  const [editing, setEditing] = useState<MaintenanceContractDto | 'new' | null>(null);
  const [info, setInfo] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);
  const generate = async () => {
    try {
      const n = okData(await generateContractServiceOrders()) ?? 0;
      setInfo(t('generatedNow', { count: n }));
      void query.refetch();
    } catch (e) {
      setError(apiMessage(e, t('error')));
    }
  };
  return (
    <Stack spacing={1.5}>
      <Stack direction="row" spacing={1} useFlexGap sx={{ flexWrap: 'wrap' }}>
        <Button variant="contained" startIcon={<AddIcon />} onClick={() => setEditing('new')}>
          {t('newContract')}
        </Button>
        <Button variant="outlined" onClick={() => void generate()} disabled={contracts.length === 0}>
          {t('generate')}
        </Button>
      </Stack>
      {info && <Alert severity="success" onClose={() => setInfo(null)}>{info}</Alert>}
      {error && <Alert severity="error">{error}</Alert>}
      {contracts.length === 0 && <EmptyState title={t('contractsEmpty')} />}
      {contracts.map((c) => (
        <Paper key={c.id} variant="outlined" onClick={() => setEditing(c)} sx={{ p: 1.25, display: 'flex', gap: 1.5, alignItems: 'center', flexWrap: 'wrap', cursor: 'pointer', opacity: c.isActive ? 1 : 0.5 }}>
          <Box sx={{ flex: 1, minWidth: 200 }}>
            <Typography fontWeight={600}>{c.name}</Typography>
            <Typography variant="body2" color="text.secondary">
              {[c.customerName, c.assetLabel, t('every', { months: c.intervalMonths })].filter(Boolean).join(' · ')}
            </Typography>
          </Box>
          <Typography variant="body2">{t('nextVisit', { date: formatDate(`${c.nextDueDate}T12:00:00`) })}</Typography>
          <Typography variant="body2" color="text.secondary">
            {t('generated', { count: c.generated })}
          </Typography>
          {c.value > 0 && <Typography variant="body2">{formatMoney(c.value)}</Typography>}
          {!c.isActive && <StatusChip label={t('inactive')} />}
        </Paper>
      ))}
      {editing && <ContractDialog contract={editing === 'new' ? null : editing} t={t} onClose={() => setEditing(null)} onDone={() => { setEditing(null); void query.refetch(); }} />}
    </Stack>
  );
}

function ContractDialog({ contract, t, onClose, onDone }: { contract: MaintenanceContractDto | null; t: T; onClose: () => void; onDone: () => void }) {
  const types = (okData(useListServiceOrderTypes().data) ?? []).filter((x) => x.isActive);
  const [input, setInput] = useState('');
  const [q, setQ] = useState('');
  useEffect(() => {
    const timer = setTimeout(() => setQ(input), 300);
    return () => clearTimeout(timer);
  }, [input]);
  const found = okData(useSearchCustomers({ q: q || undefined, page: 1, pageSize: 10 }, { query: { enabled: !contract && q.length >= 2 } }).data)?.items ?? [];
  const [customer, setCustomer] = useState<CustomerListItemDto | null>(null);
  const today = new Date().toLocaleDateString('sv-SE');
  const [form, setForm] = useState({
    name: contract?.name ?? '',
    typeId: contract?.typeId ?? '',
    services: contract?.services ?? '',
    intervalMonths: contract?.intervalMonths ?? 3,
    startDate: contract?.startDate ?? today,
    endDate: contract?.endDate ?? '',
    leadDays: contract?.leadDays ?? 7,
    value: contract?.value ?? 0,
    isActive: contract?.isActive ?? true,
  });
  const [error, setError] = useState<string | null>(null);
  const save = async () => {
    const body = { id: null, ...form, customerId: contract?.customerId ?? customer!.id, assetId: contract?.assetId ?? null, typeId: form.typeId || null, endDate: form.endDate || null, services: form.services || null };
    try {
      await (contract ? updateMaintenanceContract(contract.id, body) : createMaintenanceContract(body));
      onDone();
    } catch (e) {
      setError(apiMessage(e, t('error')));
    }
  };
  return (
    <ResponsiveDialog
      open
      title={contract?.name ?? t('newContract')}
      onClose={onClose}
      actions={
        <Button variant="contained" disabled={!form.name.trim() || (!contract && !customer) || form.intervalMonths < 1} onClick={() => void save()}>
          {t('save')}
        </Button>
      }
    >
      <Stack spacing={1.5} sx={{ minWidth: { sm: 520 } }}>
        {error && <Alert severity="error">{error}</Alert>}
        {contract ? (
          <Typography color="text.secondary">{[contract.customerName, contract.assetLabel].filter(Boolean).join(' · ')}</Typography>
        ) : (
          <Autocomplete
            value={customer}
            onChange={(_, v) => setCustomer(v)}
            inputValue={input}
            onInputChange={(_, v) => setInput(v)}
            options={customer && !found.some((o) => o.id === customer.id) ? [customer, ...found] : found}
            getOptionLabel={(o) => (o.phone ? `${o.name} · ${formatPhone(o.phone)}` : o.name)}
            isOptionEqualToValue={(a, b) => a.id === b.id}
            filterOptions={(x) => x}
            noOptionsText={t('customerHint')}
            renderInput={(params) => <TextField {...params} label={t('customer')} />}
          />
        )}
        <TextField label={t('contractName')} value={form.name} onChange={(e) => setForm({ ...form, name: e.target.value })} />
        <TextField label={t('services')} value={form.services} onChange={(e) => setForm({ ...form, services: e.target.value })} multiline minRows={2} />
        <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1.5}>
          <TextField type="number" label={t('intervalMonths')} value={form.intervalMonths} onChange={(e) => setForm({ ...form, intervalMonths: Math.min(24, Math.max(1, Number(e.target.value) || 1)) })} />
          <TextField type="number" label={t('leadDays')} value={form.leadDays} onChange={(e) => setForm({ ...form, leadDays: Math.min(60, Math.max(0, Number(e.target.value) || 0)) })} />
          {types.length > 0 && (
            <TextField select label={t('type')} value={form.typeId || types[0]!.id} onChange={(e) => setForm({ ...form, typeId: e.target.value })}>
              {types.map((x) => (
                <MenuItem key={x.id} value={x.id}>
                  {x.name}
                </MenuItem>
              ))}
            </TextField>
          )}
        </Stack>
        <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1.5}>
          <DateField label={t('startDate')} value={form.startDate} onChange={(v) => setForm({ ...form, startDate: v })} disabled={(contract?.generated ?? 0) > 0} />
          <DateField label={t('endDate')} value={form.endDate} onChange={(v) => setForm({ ...form, endDate: v })} />
          <MoneyField label={t('value')} value={form.value} onChange={(v) => setForm({ ...form, value: v })} />
        </Stack>
        {contract && <FormControlLabel control={<Checkbox checked={form.isActive} onChange={(e) => setForm({ ...form, isActive: e.target.checked })} />} label={t('active')} />}
      </Stack>
    </ResponsiveDialog>
  );
}

// ============================================================ Configurações (armazenagem, avisos, chamados)

export function ServiceOrdersSettingsPanel({ requestUrl }: { requestUrl: string | null }) {
  const t = useTranslations('serviceOrders');
  const query = useGetServiceOrdersSettings();
  const settings = okData(query.data);
  const [form, setForm] = useState<{ storageGraceDays: number; storageFeePerDay: number; readyNotice: boolean; publicRequests: boolean } | null>(null);
  const [info, setInfo] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);
  useEffect(() => {
    if (settings && !form) setForm({ ...settings });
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
  return (
    <Paper variant="outlined" sx={{ p: 2, maxWidth: 640 }}>
      <Stack spacing={1.5}>
        {info && <Alert severity="success" onClose={() => setInfo(null)}>{info}</Alert>}
        {error && <Alert severity="error">{error}</Alert>}
        <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1.5}>
          <TextField type="number" label={t('storageGraceDays')} value={form.storageGraceDays} onChange={(e) => setForm({ ...form, storageGraceDays: Math.max(0, Number(e.target.value) || 0) })} />
          <MoneyField label={t('storageFeePerDay')} value={form.storageFeePerDay} onChange={(v) => setForm({ ...form, storageFeePerDay: v })} />
        </Stack>
        <FormControlLabel control={<Checkbox checked={form.readyNotice} onChange={(e) => setForm({ ...form, readyNotice: e.target.checked })} />} label={t('readyNotice')} />
        <FormControlLabel control={<Checkbox checked={form.publicRequests} onChange={(e) => setForm({ ...form, publicRequests: e.target.checked })} />} label={t('publicRequests')} />
        {form.publicRequests && requestUrl && (
          <Typography variant="body2" color="text.secondary">
            {requestUrl}
          </Typography>
        )}
        <Stack direction="row" spacing={1} useFlexGap sx={{ flexWrap: 'wrap' }}>
          <Button variant="contained" onClick={() => void run(async () => { await updateServiceOrdersSettings(form); return t('saved'); })}>
            {t('save')}
          </Button>
          <Button onClick={() => void run(async () => t('storageNoticesSent', { count: okData(await sendServiceOrderStorageNotices()) ?? 0 }))}>{t('storageNotices')}</Button>
        </Stack>
      </Stack>
    </Paper>
  );
}
