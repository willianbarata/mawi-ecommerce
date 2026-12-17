'use client';

import ArrowBackIcon from '@mui/icons-material/ArrowBack';
import CallSplitIcon from '@mui/icons-material/CallSplit';
import DeleteOutlineIcon from '@mui/icons-material/DeleteOutline';
import RestaurantMenuIcon from '@mui/icons-material/RestaurantMenu';
import SendIcon from '@mui/icons-material/Send';
import Alert from '@mui/material/Alert';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Checkbox from '@mui/material/Checkbox';
import Chip from '@mui/material/Chip';
import Divider from '@mui/material/Divider';
import FormControlLabel from '@mui/material/FormControlLabel';
import IconButton from '@mui/material/IconButton';
import List from '@mui/material/List';
import ListItemButton from '@mui/material/ListItemButton';
import ListItemText from '@mui/material/ListItemText';
import MenuItem from '@mui/material/MenuItem';
import Paper from '@mui/material/Paper';
import Stack from '@mui/material/Stack';
import Switch from '@mui/material/Switch';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import {
  addTabItems,
  addTabPayment,
  approveTabItems,
  cancelTabItem,
  closeTab,
  okData,
  removeTabPayment,
  requestTabBill,
  sendTabToKitchen,
  transferTab,
  updateTab,
  useGetTab,
  useGetWaiterMenu,
  useListDiningTables,
  type PublicMenuItemDto,
  type TabDto,
  type TabItemDto,
} from '@mawi/api-client';
import { LoadingSkeleton, MenuItemPicker, MoneyField, ResponsiveDialog, SearchField, StatusChip } from '@mawi/ui';
import { formatMoney } from '@mawi/utils';
import { useTranslations } from 'next-intl';
import { useEffect, useMemo, useState } from 'react';
import { apiMessage } from '@/features/storefront/store';
import { isOffline, loadPending, savePending, type PendingTabItem } from './dining';

type T = ReturnType<typeof useTranslations<'dining'>>;

const METHODS = ['Cash', 'Pix', 'CreditCard', 'DebitCard', 'Voucher'] as const;
const STATUS_TONE: Record<string, 'neutral' | 'info' | 'warning' | 'success' | 'danger'> = { Pending: 'info', AwaitingApproval: 'warning', Sent: 'success', Canceled: 'neutral' };

/** Conta da mesa no app do garçom (F8-FE-02/04): lançar com complementos, enviar à cozinha, transferir, dividir e fechar. */
export function TabScreen({ tabId, onBack }: { tabId: string; onBack: () => void }) {
  const t = useTranslations('dining');
  const [parts, setParts] = useState(1);
  const query = useGetTab(tabId, { parts }, { query: { refetchInterval: 8000 } });
  const tab = okData(query.data);
  const [pending, setPending] = useState<PendingTabItem[]>([]);
  const [picking, setPicking] = useState(false);
  const [message, setMessage] = useState<{ tone: 'error' | 'info' | 'success'; text: string } | null>(null);
  const [canceling, setCanceling] = useState<TabItemDto | null>(null);
  const [transferring, setTransferring] = useState(false);
  const [billOpen, setBillOpen] = useState(false);

  useEffect(() => setPending(loadPending(window.localStorage, tabId)), [tabId]);
  const keep = (items: PendingTabItem[]) => {
    setPending(items);
    savePending(window.localStorage, tabId, items);
  };

  const refresh = (next?: TabDto | undefined) => {
    if (next) void query.refetch();
  };

  const run = async (action: () => Promise<unknown>) => {
    try {
      const r = await action();
      setMessage(null);
      void query.refetch();
      return r;
    } catch (e) {
      setMessage({ tone: 'error', text: apiMessage(e, t('error')) });
      return undefined;
    }
  };

  /** CA-FOOD-05: envia o que está no aparelho; sem internet fica guardado e o mesmo clientId evita duplicar depois. */
  const send = async () => {
    try {
      if (pending.length > 0) {
        await addTabItems(tabId, { items: pending.map(({ clientId, itemId, variantId, quantity, notes, modifiers }) => ({ clientId, itemId, variantId, quantity, notes, modifiers })), send: true });
        keep([]);
      } else {
        await sendTabToKitchen(tabId);
      }
      setMessage(null);
      void query.refetch();
    } catch (e) {
      setMessage(isOffline(e) ? { tone: 'info', text: t('savedOffline') } : { tone: 'error', text: apiMessage(e, t('error')) });
    }
  };

  if (!tab) return <LoadingSkeleton />;
  const open = tab.status === 'Open' || tab.status === 'BillRequested';
  const unsent = tab.items.filter((i) => i.status === 'Pending').length + pending.length;
  const awaiting = tab.items.some((i) => i.status === 'AwaitingApproval');

  return (
    <Stack spacing={2} sx={{ pb: 10 }}>
      <Stack direction="row" alignItems="center" spacing={1}>
        <IconButton aria-label={t('back')} onClick={onBack}>
          <ArrowBackIcon />
        </IconButton>
        <Box sx={{ flex: 1 }}>
          <Typography variant="h5" component="h1" fontWeight={700}>
            {tab.label}
          </Typography>
          <Typography variant="body2" color="text.secondary">
            {t('people', { count: tab.people })}
            {tab.customerName ? ` · ${tab.customerName}` : ''}
          </Typography>
        </Box>
        <Typography variant="h5" fontWeight={800} color="primary">
          {formatMoney(tab.bill.total)}
        </Typography>
      </Stack>

      {message && (
        <Alert severity={message.tone} onClose={() => setMessage(null)}>
          {message.text}
        </Alert>
      )}
      {!open && tab.orderNumber && <Alert severity="success">{t('closed', { number: tab.orderNumber })}</Alert>}
      {awaiting && open && (
        <Alert severity="warning" action={<Button onClick={() => void run(() => approveTabItems(tabId))}>{t('approve')}</Button>}>
          {t('awaitingApproval', { count: tab.items.filter((i) => i.status === 'AwaitingApproval').length })}
        </Alert>
      )}

      {open && (
        <Stack direction="row" spacing={1} flexWrap="wrap" useFlexGap>
          <Button variant="contained" startIcon={<RestaurantMenuIcon />} onClick={() => setPicking(true)}>
            {t('addItems')}
          </Button>
          <Button variant="contained" color="success" startIcon={<SendIcon />} disabled={unsent === 0} onClick={() => void send()}>
            {t('sendKitchen')} {unsent > 0 ? `(${unsent})` : ''}
          </Button>
          <Button startIcon={<CallSplitIcon />} onClick={() => setTransferring(true)}>
            {t('transfer')}
          </Button>
          <Button onClick={() => void run(() => requestTabBill(tabId))} disabled={tab.status === 'BillRequested'}>
            {t('requestBill')}
          </Button>
          <Button variant="outlined" onClick={() => setBillOpen(true)}>
            {t('billTitle')}
          </Button>
        </Stack>
      )}

      {pending.length > 0 && (
        <Paper variant="outlined" sx={{ p: 1.5 }}>
          <Typography variant="subtitle2" gutterBottom>
            {t('toSend', { count: pending.length })}
          </Typography>
          {pending.map((p) => (
            <Stack key={p.clientId} direction="row" alignItems="center" spacing={1}>
              <Box sx={{ flex: 1, minWidth: 0 }}>
                <Typography noWrap>
                  {p.quantity} × {p.name}
                </Typography>
                {p.description && (
                  <Typography variant="caption" color="text.secondary" noWrap display="block">
                    {p.description}
                  </Typography>
                )}
              </Box>
              <Typography>{formatMoney(p.unitEstimate * p.quantity)}</Typography>
              <IconButton size="small" aria-label={t('cancelItem')} onClick={() => keep(pending.filter((x) => x.clientId !== p.clientId))}>
                <DeleteOutlineIcon fontSize="small" />
              </IconButton>
            </Stack>
          ))}
        </Paper>
      )}

      <Paper variant="outlined">
        <Typography variant="subtitle1" fontWeight={700} sx={{ p: 1.5, pb: 0 }}>
          {t('itemsTitle')}
        </Typography>
        <List dense>
          {tab.items.map((i) => (
            <Box key={i.id} sx={{ display: 'flex', alignItems: 'center', px: 1.5, py: 0.75, opacity: i.status === 'Canceled' ? 0.5 : 1 }}>
              <Box sx={{ flex: 1, minWidth: 0 }}>
                <Typography sx={{ textDecoration: i.status === 'Canceled' ? 'line-through' : 'none' }}>
                  {i.quantity} × {i.name}
                </Typography>
                {(i.modifiers.length > 0 || i.notes) && (
                  <Typography variant="caption" color="text.secondary" display="block">
                    {[...i.modifiers, i.notes ? `Obs: ${i.notes}` : null].filter(Boolean).join(' · ')}
                  </Typography>
                )}
                {i.cancelReason && (
                  <Typography variant="caption" color="error" display="block">
                    {i.cancelReason}
                  </Typography>
                )}
              </Box>
              <StatusChip label={t(`status${i.status as 'Pending'}`)} tone={STATUS_TONE[i.status] ?? 'neutral'} />
              <Typography sx={{ minWidth: 80, textAlign: 'right' }}>{formatMoney(i.total)}</Typography>
              {open && i.status !== 'Canceled' && (
                <IconButton size="small" aria-label={t('cancelItem')} onClick={() => setCanceling(i)}>
                  <DeleteOutlineIcon fontSize="small" />
                </IconButton>
              )}
            </Box>
          ))}
        </List>
      </Paper>

      {picking && <MenuPicker onClose={() => setPicking(false)} onAdd={(p) => keep([...pending, p])} t={t} />}
      <CancelItemDialog item={canceling} t={t} onClose={() => setCanceling(null)} onConfirm={async (reason) => {
        if (!canceling) return;
        await run(() => cancelTabItem(tabId, canceling.id, { reason }));
        setCanceling(null);
      }} />
      <TransferDialog open={transferring} tab={tab} t={t} onClose={() => setTransferring(false)} onDone={(target) => {
        setTransferring(false);
        if (target.id !== tabId) onBack();
        else refresh(target);
      }} onError={(text) => setMessage({ tone: 'error', text })} />
      <BillDialog open={billOpen} tab={tab} parts={parts} onParts={setParts} t={t} onClose={() => setBillOpen(false)} run={run} />
    </Stack>
  );
}

function MenuPicker({ onClose, onAdd, t }: { onClose: () => void; onAdd: (p: PendingTabItem) => void; t: T }) {
  const menu = okData(useGetWaiterMenu().data);
  const [category, setCategory] = useState<string>('all');
  const [q, setQ] = useState('');
  const [item, setItem] = useState<PublicMenuItemDto | null>(null);
  const items = useMemo(() => {
    const all = (menu?.categories ?? []).filter((c) => category === 'all' || c.id === category).flatMap((c) => c.items);
    const term = q.trim().toLocaleLowerCase('pt-BR');
    return term ? all.filter((i) => i.name.toLocaleLowerCase('pt-BR').includes(term)) : all;
  }, [menu, category, q]);

  return (
    <>
      <ResponsiveDialog open={!item} title={t('addItems')} onClose={onClose}>
        <Stack spacing={1.5} sx={{ minWidth: { sm: 460 } }}>
          <SearchField value={q} onChange={setQ} placeholder={t('searchMenu')} autoFocus />
          <Stack direction="row" spacing={1} sx={{ overflowX: 'auto', pb: 0.5 }}>
            <Chip label={t('allCategories')} color={category === 'all' ? 'primary' : 'default'} onClick={() => setCategory('all')} />
            {(menu?.categories ?? []).map((c) => (
              <Chip key={c.id} label={c.name} color={category === c.id ? 'primary' : 'default'} onClick={() => setCategory(c.id)} />
            ))}
          </Stack>
          {!menu ? (
            <LoadingSkeleton rows={4} />
          ) : (
            <List dense sx={{ maxHeight: 420, overflow: 'auto' }}>
              {items.map((i) => (
                <ListItemButton key={i.id} disabled={!i.available} onClick={() => setItem(i)}>
                  <ListItemText primary={i.name} secondary={i.description} />
                  <Typography fontWeight={600}>{formatMoney(i.price)}</Typography>
                </ListItemButton>
              ))}
            </List>
          )}
        </Stack>
      </ResponsiveDialog>
      {item && (
        <MenuItemPicker
          item={item}
          addLabel={(price) => t('addToTab', { price })}
          onClose={() => setItem(null)}
          onAdd={(p) => {
            onAdd({ clientId: crypto.randomUUID(), itemId: p.itemId, variantId: p.variantId, quantity: p.quantity, notes: p.notes, modifiers: p.modifiers, name: item.name, description: p.description, unitEstimate: p.unitEstimate });
            setItem(null);
          }}
        />
      )}
    </>
  );
}

function CancelItemDialog({ item, t, onClose, onConfirm }: { item: TabItemDto | null; t: T; onClose: () => void; onConfirm: (reason: string | null) => Promise<void> }) {
  const [reason, setReason] = useState('');
  useEffect(() => setReason(''), [item]);
  const sent = item?.status === 'Sent';
  return (
    <ResponsiveDialog
      open={Boolean(item)}
      title={t('cancelItem')}
      onClose={onClose}
      actions={
        <Button color="error" variant="contained" disabled={sent && !reason.trim()} onClick={() => void onConfirm(reason.trim() || null)}>
          {t('cancelItem')}
        </Button>
      }
    >
      <Stack spacing={2} sx={{ minWidth: { sm: 360 } }}>
        <Typography fontWeight={600}>
          {item?.quantity} × {item?.name}
        </Typography>
        {sent && <Alert severity="warning">{t('cancelSentHint')}</Alert>}
        <TextField label={t('cancelReason')} value={reason} onChange={(e) => setReason(e.target.value)} required={sent} autoFocus />
      </Stack>
    </ResponsiveDialog>
  );
}

function TransferDialog({ open, tab, t, onClose, onDone, onError }: { open: boolean; tab: TabDto; t: T; onClose: () => void; onDone: (target: TabDto) => void; onError: (text: string) => void }) {
  const tables = (okData(useListDiningTables({ query: { enabled: open } }).data) ?? []).filter((x) => x.id !== tab.tableId && x.isActive);
  const [target, setTarget] = useState('');
  const [selected, setSelected] = useState<string[]>([]);
  const [whole, setWhole] = useState(true);
  useEffect(() => {
    if (open) {
      setTarget('');
      setSelected([]);
      setWhole(true);
    }
  }, [open]);

  const submit = async () => {
    try {
      const r = okData(await transferTab(tab.id, { tableId: target, itemIds: whole ? null : selected }));
      if (r) onDone(r);
    } catch (e) {
      onError(apiMessage(e, t('error')));
    }
  };

  return (
    <ResponsiveDialog open={open} title={t('transferTitle')} onClose={onClose} actions={<Button variant="contained" disabled={!target || (!whole && selected.length === 0)} onClick={() => void submit()}>{t('transfer')}</Button>}>
      <Stack spacing={2} sx={{ minWidth: { sm: 380 } }}>
        <TextField select label={t('targetTable')} value={target} onChange={(e) => setTarget(e.target.value)}>
          {tables.map((x) => (
            <MenuItem key={x.id} value={x.id}>
              {x.number} · {t(x.status === 'Free' ? 'free' : x.status === 'BillRequested' ? 'billRequested' : 'occupied')}
            </MenuItem>
          ))}
        </TextField>
        <FormControlLabel control={<Switch checked={whole} onChange={(e) => setWhole(e.target.checked)} />} label={whole ? t('transferAll') : t('transferSelected')} />
        {!whole &&
          tab.items
            .filter((i) => i.status !== 'Canceled')
            .map((i) => (
              <FormControlLabel
                key={i.id}
                control={<Checkbox checked={selected.includes(i.id)} onChange={(e) => setSelected((s) => (e.target.checked ? [...s, i.id] : s.filter((x) => x !== i.id)))} />}
                label={`${i.quantity} × ${i.name}`}
              />
            ))}
      </Stack>
    </ResponsiveDialog>
  );
}

function BillDialog({ open, tab, parts, onParts, t, onClose, run }: { open: boolean; tab: TabDto; parts: number; onParts: (n: number) => void; t: T; onClose: () => void; run: (a: () => Promise<unknown>) => Promise<unknown> }) {
  const [method, setMethod] = useState<(typeof METHODS)[number]>('Pix');
  const [amount, setAmount] = useState<number | null>(null);
  const [received, setReceived] = useState<number | null>(null);
  const bill = tab.bill;
  const openTab = tab.status === 'Open' || tab.status === 'BillRequested';

  useEffect(() => {
    if (open) setAmount(bill.parts[0] && bill.balance > 0 ? Math.min(bill.parts[0], bill.balance) : bill.balance);
  }, [open, bill.balance, bill.parts]);

  const pay = async () => {
    if (!amount) return;
    await run(() => addTabPayment(tab.id, { method, amount, received: method === 'Cash' && received ? received : null, reference: null }));
    setReceived(null);
  };

  return (
    <ResponsiveDialog open={open} title={`${t('billTitle')} · ${tab.label}`} onClose={onClose}
      actions={openTab ? <Button variant="contained" color="success" disabled={bill.balance > 0} onClick={() => void run(async () => { await closeTab(tab.id); onClose(); })}>{t('closeTab')}</Button> : undefined}>
      <Stack spacing={1.25} sx={{ minWidth: { sm: 400 } }}>
        <Line label={t('items')} value={formatMoney(bill.items)} />
        <Line label={t('serviceFee', { percent: bill.serviceFeePercent })} value={formatMoney(bill.serviceFee)} />
        {openTab && (
          <FormControlLabel
            control={<Switch checked={tab.serviceFeeRemoved} onChange={(e) => void run(() => updateTab(tab.id, { people: tab.people, serviceFeeRemoved: e.target.checked }))} />}
            label={t('removeServiceFee')}
          />
        )}
        {bill.couvert > 0 && <Line label={t('couvert')} value={formatMoney(bill.couvert)} />}
        <Divider />
        <Line label={t('total')} value={formatMoney(bill.total)} strong />
        <Line label={t('paid')} value={formatMoney(bill.paid)} />
        <Line label={t('balance')} value={formatMoney(bill.balance)} strong tone={bill.balance > 0 ? 'error.main' : 'success.main'} />

        <Stack direction="row" spacing={1} alignItems="center">
          <Typography>{t('splitIn')}</Typography>
          <TextField select size="small" value={parts} onChange={(e) => onParts(Number(e.target.value))} sx={{ width: 90 }}>
            {[1, 2, 3, 4, 5, 6, 8, 10].map((n) => (
              <MenuItem key={n} value={n}>
                {n}
              </MenuItem>
            ))}
          </TextField>
        </Stack>
        {parts > 1 && (
          <Stack direction="row" spacing={1} flexWrap="wrap" useFlexGap>
            {bill.parts.map((p, i) => (
              <Chip key={i} label={t('part', { index: i + 1, value: formatMoney(p) })} onClick={() => setAmount(Math.min(p, bill.balance))} />
            ))}
          </Stack>
        )}

        {openTab && bill.balance > 0 && (
          <Stack spacing={1}>
            <Stack direction="row" spacing={0.5} flexWrap="wrap" useFlexGap>
              {METHODS.map((m) => (
                <Button key={m} size="small" variant={method === m ? 'contained' : 'outlined'} onClick={() => setMethod(m)}>
                  {t(`method${m}`)}
                </Button>
              ))}
            </Stack>
            <MoneyField label={t('amount')} value={amount} onChange={setAmount} />
            {method === 'Cash' && <MoneyField label={t('received')} value={received} onChange={setReceived} />}
            <Button variant="contained" disabled={!amount || amount > bill.balance} onClick={() => void pay()}>
              {t('receive')} {amount ? formatMoney(amount) : ''}
            </Button>
          </Stack>
        )}

        {tab.payments.length > 0 && (
          <>
            <Typography variant="subtitle2">{t('payments')}</Typography>
            {tab.payments.map((p) => (
              <Stack key={p.id} direction="row" alignItems="center">
                <Typography sx={{ flex: 1 }}>{t(`method${p.method as 'Cash'}`)}</Typography>
                <Typography>{formatMoney(p.amount)}</Typography>
                {openTab && (
                  <IconButton size="small" aria-label={t('delete')} onClick={() => void run(() => removeTabPayment(tab.id, p.id))}>
                    <DeleteOutlineIcon fontSize="small" />
                  </IconButton>
                )}
              </Stack>
            ))}
          </>
        )}
      </Stack>
    </ResponsiveDialog>
  );
}

function Line({ label, value, strong, tone }: { label: string; value: string; strong?: boolean; tone?: string }) {
  return (
    <Stack direction="row" justifyContent="space-between">
      <Typography color={strong ? 'text.primary' : 'text.secondary'} fontWeight={strong ? 700 : 400}>
        {label}
      </Typography>
      <Typography fontWeight={strong ? 800 : 500} color={tone}>
        {value}
      </Typography>
    </Stack>
  );
}
