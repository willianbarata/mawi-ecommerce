'use client';

import AddIcon from '@mui/icons-material/Add';
import Alert from '@mui/material/Alert';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Chip from '@mui/material/Chip';
import Divider from '@mui/material/Divider';
import MenuItem from '@mui/material/MenuItem';
import Paper from '@mui/material/Paper';
import Stack from '@mui/material/Stack';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import {
  addPreorderPayment,
  advancePreorder,
  createPreorder,
  createPreorderProduct,
  deletePreorderProduct,
  okData,
  useGetProductionPlan,
  useListPreorderProducts,
  useListPreorders,
  useSearchCatalogItems,
  type PreorderDto,
} from '@orbe/api-client';
import { DateField, EmptyState, LoadingSkeleton, MoneyField, PhoneField, ResponsiveDialog, StatusChip } from '@orbe/ui';
import { formatDate, formatMoney } from '@orbe/utils';
import { useTranslations } from 'next-intl';
import { useState } from 'react';
import { apiMessage } from '@/features/storefront/store';

type T = ReturnType<typeof useTranslations<'preorders'>>;

const TONE: Record<string, 'neutral' | 'info' | 'warning' | 'success' | 'danger'> = {
  AwaitingDeposit: 'warning',
  Confirmed: 'info',
  InProduction: 'info',
  Ready: 'success',
  Delivered: 'neutral',
  Canceled: 'danger',
};
const NEXT: Record<string, string | undefined> = { Confirmed: 'InProduction', InProduction: 'Ready', Ready: 'Delivered' };

const localToday = () => {
  const d = new Date();
  return new Date(d.getTime() - d.getTimezoneOffset() * 60000).toISOString().slice(0, 10);
};

/** Encomendas (F8-FE-05): lista por data, sinal e saldo, avanço da produção e plano do dia. */
export function PreordersScreen({ canManage }: { canManage: boolean }) {
  const t = useTranslations('preorders');
  const [date, setDate] = useState(localToday());
  const list = useListPreorders({ from: localToday() }, { query: { refetchInterval: 15000 } });
  const plan = okData(useGetProductionPlan({ date }).data);
  const [paying, setPaying] = useState<PreorderDto | null>(null);
  const [creating, setCreating] = useState(false);
  const [message, setMessage] = useState<{ ok: boolean; text: string } | null>(null);
  const preorders = okData(list.data);

  const run = async (a: () => Promise<unknown>) => {
    try {
      await a();
      setMessage(null);
      void list.refetch();
    } catch (e) {
      setMessage({ ok: false, text: apiMessage(e, t('error')) });
    }
  };

  return (
    <Stack spacing={3}>
      {message && <Alert severity={message.ok ? 'success' : 'error'}>{message.text}</Alert>}

      <Paper variant="outlined" sx={{ p: 2 }}>
        <Stack direction={{ xs: 'column', sm: 'row' }} spacing={2} alignItems={{ sm: 'center' }} sx={{ mb: 1 }}>
          <Typography variant="h6" sx={{ flex: 1 }}>
            {t('plan')}
          </Typography>
          <DateField label={t('date')} value={date} onChange={setDate} size="small" />
        </Stack>
        {!plan ? (
          <LoadingSkeleton rows={2} />
        ) : plan.items.length === 0 ? (
          <Typography color="text.secondary">{t('planEmpty')}</Typography>
        ) : (
          <Stack divider={<Divider />}>
            {plan.items.map((i) => (
              <Stack key={i.name} direction="row" justifyContent="space-between" sx={{ py: 0.75 }}>
                <Typography>{i.name}</Typography>
                <Typography fontWeight={700}>
                  {i.quantity} · {t('orders', { count: i.orders })}
                </Typography>
              </Stack>
            ))}
          </Stack>
        )}
      </Paper>

      <Stack direction="row" alignItems="center">
        <Typography variant="h6" sx={{ flex: 1 }}>
          {t('upcoming')}
        </Typography>
        {canManage && (
          <Button variant="contained" startIcon={<AddIcon />} onClick={() => setCreating(true)}>
            {t('new')}
          </Button>
        )}
      </Stack>
      {!preorders ? (
        <LoadingSkeleton />
      ) : preorders.length === 0 ? (
        <EmptyState title={t('empty')} description={t('emptyHint')} />
      ) : (
        <Stack spacing={1.5}>
          {preorders.map((p) => (
            <Paper key={p.id} variant="outlined" sx={{ p: 2 }}>
              <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1} justifyContent="space-between">
                <Box>
                  <Typography fontWeight={700}>
                    {formatDate(`${p.readyDate}T12:00:00`)} {p.readyTime ? p.readyTime.slice(0, 5) : ''} · {p.customerName}
                  </Typography>
                  <Typography variant="body2" color="text.secondary">
                    {p.lines.map((l) => `${l.quantity} × ${l.name}`).join(', ')}
                  </Typography>
                  {p.notes && <Typography variant="body2">{p.notes}</Typography>}
                </Box>
                <Stack alignItems={{ sm: 'flex-end' }} spacing={0.5}>
                  <StatusChip label={t(`status${p.status as 'Confirmed'}`)} tone={TONE[p.status] ?? 'neutral'} />
                  <Typography variant="body2">
                    {formatMoney(p.total)} · {t('deposit')} {formatMoney(p.deposit)} · {t('paid')} {formatMoney(p.paid)}
                  </Typography>
                  {p.source === 'store' && <Chip size="small" label={t('fromStore')} />}
                </Stack>
              </Stack>
              {canManage && p.status !== 'Delivered' && p.status !== 'Canceled' && (
                <Stack direction="row" spacing={1} sx={{ mt: 1 }} flexWrap="wrap" useFlexGap>
                  {p.balance > 0 && (
                    <Button size="small" variant="outlined" onClick={() => setPaying(p)}>
                      {p.paid < p.deposit ? t('receiveDeposit') : t('receiveBalance')}
                    </Button>
                  )}
                  {NEXT[p.status] && (
                    <Button size="small" variant="contained" disabled={NEXT[p.status] === 'Delivered' && p.balance > 0} onClick={() => void run(() => advancePreorder(p.id, { status: NEXT[p.status]! }))}>
                      {t(`to${NEXT[p.status] as 'Ready'}`)}
                    </Button>
                  )}
                  <Button size="small" color="error" onClick={() => void run(() => advancePreorder(p.id, { status: 'Canceled' }))}>
                    {t('cancel')}
                  </Button>
                </Stack>
              )}
            </Paper>
          ))}
        </Stack>
      )}

      <PayDialog preorder={paying} t={t} onClose={() => setPaying(null)} onPay={async (method, amount) => {
        if (!paying) return;
        await run(() => addPreorderPayment(paying.id, { method, amount }));
        setPaying(null);
      }} />
      <CreateDialog open={creating} t={t} onClose={() => setCreating(false)} onCreated={() => { setCreating(false); void list.refetch(); }} />
    </Stack>
  );
}

function PayDialog({ preorder, t, onClose, onPay }: { preorder: PreorderDto | null; t: T; onClose: () => void; onPay: (method: string, amount: number) => Promise<void> }) {
  const [method, setMethod] = useState('Pix');
  const [amount, setAmount] = useState<number | null>(null);
  const suggested = preorder ? (preorder.paid < preorder.deposit ? preorder.deposit - preorder.paid : preorder.balance) : 0;
  return (
    <ResponsiveDialog open={Boolean(preorder)} title={t('payment')} onClose={onClose} actions={<Button variant="contained" onClick={() => void onPay(method, amount ?? suggested)}>{t('receive')}</Button>}>
      <Stack spacing={2} sx={{ minWidth: { sm: 340 } }}>
        <TextField select label={t('method')} value={method} onChange={(e) => setMethod(e.target.value)}>
          {['Pix', 'Cash', 'CreditCard', 'DebitCard'].map((m) => (
            <MenuItem key={m} value={m}>
              {t(`method${m as 'Pix'}`)}
            </MenuItem>
          ))}
        </TextField>
        <MoneyField label={t('amount')} value={amount ?? suggested} onChange={setAmount} />
      </Stack>
    </ResponsiveDialog>
  );
}

function CreateDialog({ open, t, onClose, onCreated }: { open: boolean; t: T; onClose: () => void; onCreated: () => void }) {
  const products = okData(useListPreorderProducts({ query: { enabled: open } }).data) ?? [];
  const [form, setForm] = useState({ name: '', phone: '', date: '', time: '', itemId: '', quantity: 1, notes: '' });
  const [error, setError] = useState<string | null>(null);
  const submit = async () => {
    try {
      await createPreorder({
        customerName: form.name,
        customerPhone: form.phone,
        readyDate: form.date,
        readyTime: form.time ? `${form.time}:00` : null,
        notes: form.notes || null,
        items: [{ clientId: crypto.randomUUID(), itemId: form.itemId, variantId: null, quantity: form.quantity, notes: null, modifiers: [] }],
        source: 'panel',
      });
      setError(null);
      onCreated();
    } catch (e) {
      setError(apiMessage(e, t('error')));
    }
  };
  return (
    <ResponsiveDialog open={open} title={t('new')} onClose={onClose} actions={<Button variant="contained" disabled={!form.name || !form.phone || !form.date || !form.itemId} onClick={() => void submit()}>{t('save')}</Button>}>
      <Stack spacing={1.5} sx={{ minWidth: { sm: 380 } }}>
        {error && <Alert severity="error">{error}</Alert>}
        <TextField label={t('customer')} value={form.name} onChange={(e) => setForm({ ...form, name: e.target.value })} />
        <PhoneField label={t('phone')} value={form.phone} onChange={(v) => setForm({ ...form, phone: v })} />
        <Stack direction="row" spacing={1}>
          <DateField label={t('date')} value={form.date} onChange={(v) => setForm({ ...form, date: v })} />
          <TextField type="time" label={t('time')} value={form.time} onChange={(e) => setForm({ ...form, time: e.target.value })} slotProps={{ inputLabel: { shrink: true } }} />
        </Stack>
        <TextField select label={t('product')} value={form.itemId} onChange={(e) => setForm({ ...form, itemId: e.target.value })}>
          {products.filter((p) => p.isActive).map((p) => (
            <MenuItem key={p.itemId} value={p.itemId}>
              {p.itemName} · {t('lead', { hours: p.leadTimeHours })}
            </MenuItem>
          ))}
        </TextField>
        <TextField type="number" label={t('quantity')} value={form.quantity} onChange={(e) => setForm({ ...form, quantity: Math.max(1, Number(e.target.value) || 1) })} />
        <TextField label={t('notes')} value={form.notes} onChange={(e) => setForm({ ...form, notes: e.target.value })} multiline minRows={2} />
      </Stack>
    </ResponsiveDialog>
  );
}

/** Itens vendidos por encomenda: antecedência, capacidade diária e sinal. */
export function PreorderProductsPanel() {
  const t = useTranslations('preorders');
  const query = useListPreorderProducts();
  const products = okData(query.data) ?? [];
  const items = okData(useSearchCatalogItems({ pageSize: 200 }).data)?.items ?? [];
  const [form, setForm] = useState({ itemId: '', lead: 48, capacity: 0, deposit: 50 });
  const [error, setError] = useState<string | null>(null);

  const add = async () => {
    try {
      await createPreorderProduct({ id: null, itemId: form.itemId, leadTimeHours: form.lead, dailyCapacity: form.capacity, depositPercent: form.deposit, isActive: true });
      setError(null);
      void query.refetch();
    } catch (e) {
      setError(apiMessage(e, t('error')));
    }
  };

  return (
    <Stack spacing={2}>
      {error && <Alert severity="error">{error}</Alert>}
      <Paper variant="outlined" sx={{ p: 2 }}>
        <Stack direction={{ xs: 'column', md: 'row' }} spacing={1}>
          <TextField select size="small" label={t('product')} value={form.itemId} onChange={(e) => setForm({ ...form, itemId: e.target.value })} sx={{ minWidth: 240 }}>
            {items.map((i) => (
              <MenuItem key={i.id} value={i.id}>
                {i.name}
              </MenuItem>
            ))}
          </TextField>
          <TextField size="small" type="number" label={t('leadHours')} value={form.lead} onChange={(e) => setForm({ ...form, lead: Number(e.target.value) || 0 })} />
          <TextField size="small" type="number" label={t('capacity')} value={form.capacity} onChange={(e) => setForm({ ...form, capacity: Number(e.target.value) || 0 })} helperText={t('capacityHint')} />
          <TextField size="small" type="number" label={t('depositPercent')} value={form.deposit} onChange={(e) => setForm({ ...form, deposit: Number(e.target.value) || 0 })} />
          <Button variant="contained" disabled={!form.itemId} onClick={() => void add()}>
            {t('add')}
          </Button>
        </Stack>
      </Paper>
      {products.map((p) => (
        <Paper key={p.id} variant="outlined" sx={{ p: 1.5, display: 'flex', alignItems: 'center', gap: 1 }}>
          <Typography sx={{ flex: 1 }} fontWeight={600}>
            {p.itemName}
          </Typography>
          <Typography variant="body2" color="text.secondary">
            {t('lead', { hours: p.leadTimeHours })} · {p.dailyCapacity > 0 ? t('perDay', { count: p.dailyCapacity }) : t('noLimit')} · {t('depositShort', { percent: p.depositPercent })}
          </Typography>
          <Button size="small" color="error" onClick={() => void deletePreorderProduct(p.id).then(() => query.refetch())}>
            {t('remove')}
          </Button>
        </Paper>
      ))}
    </Stack>
  );
}
