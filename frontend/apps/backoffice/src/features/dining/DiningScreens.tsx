'use client';

import AddIcon from '@mui/icons-material/Add';
import NotificationsActiveIcon from '@mui/icons-material/NotificationsActive';
import QrCode2Icon from '@mui/icons-material/QrCode2';
import Alert from '@mui/material/Alert';
import Badge from '@mui/material/Badge';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Card from '@mui/material/Card';
import CardActionArea from '@mui/material/CardActionArea';
import Checkbox from '@mui/material/Checkbox';
import FormControlLabel from '@mui/material/FormControlLabel';
import IconButton from '@mui/material/IconButton';
import MenuItem from '@mui/material/MenuItem';
import Paper from '@mui/material/Paper';
import Stack from '@mui/material/Stack';
import Switch from '@mui/material/Switch';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import {
  attendDiningTable,
  createDiningArea,
  createDiningTable,
  createKitchenStation,
  deleteDiningArea,
  deleteDiningTable,
  deleteKitchenStation,
  okData,
  openTab,
  regenerateDiningTableQr,
  updateDiningSettings,
  updateKitchenStation,
  useGetDiningSettings,
  useGetStorefrontAdmin,
  useListCategories,
  useListDiningAreas,
  useListDiningTables,
  useListKitchenStations,
  useListOpenTabs,
  useListPosTerminals,
  type DiningTableDto,
  type KitchenStationDto,
} from '@orbe/api-client';
import { EmptyState, LoadingSkeleton, MoneyField, ResponsiveDialog } from '@orbe/ui';
import { formatMoney } from '@orbe/utils';
import { useTranslations } from 'next-intl';
import QRCode from 'qrcode';
import { useEffect, useState } from 'react';
import { apiMessage } from '@/features/storefront/store';
import { minutesSince, tableUrl } from './dining';

type T = ReturnType<typeof useTranslations<'dining'>>;

const tone = (status: string) => (status === 'Free' ? 'default' : status === 'BillRequested' ? 'warning' : 'primary') as 'default' | 'warning' | 'primary';

/** Mapa de mesas (F8-FE-01): cores por status, tempo, total, chamados e pedidos do QR para aprovar. */
export function TableMap({ onOpenTab }: { onOpenTab: (tabId: string) => void }) {
  const t = useTranslations('dining');
  const areas = okData(useListDiningAreas().data) ?? [];
  const tablesQuery = useListDiningTables({ query: { refetchInterval: 5000 } });
  const tables = okData(tablesQuery.data);
  const tabs = (okData(useListOpenTabs({ query: { refetchInterval: 5000 } }).data) ?? []).filter((x) => !x.tableId);
  const [opening, setOpening] = useState<DiningTableDto | 'individual' | null>(null);
  const [now, setNow] = useState(() => new Date());
  useEffect(() => {
    const id = setInterval(() => setNow(new Date()), 30000);
    return () => clearInterval(id);
  }, []);

  if (!tables) return <LoadingSkeleton variant="cards" />;
  if (tables.length === 0) return <EmptyState title={t('noTables')} description={t('noTablesHint')} />;

  const click = (table: DiningTableDto) => {
    if (table.tabId) onOpenTab(table.tabId);
    else setOpening(table);
  };

  return (
    <Stack spacing={3}>
      {areas.map((area) => {
        const list = tables.filter((x) => x.areaId === area.id && x.isActive);
        if (list.length === 0) return null;
        return (
          <Box key={area.id}>
            <Typography variant="subtitle1" fontWeight={700} gutterBottom>
              {area.name}
            </Typography>
            <Box sx={{ display: 'grid', gap: 1.5, gridTemplateColumns: { xs: 'repeat(3, 1fr)', sm: 'repeat(5, 1fr)', md: 'repeat(7, 1fr)' } }}>
              {list.map((table) => {
                const color = tone(table.status);
                return (
                  <Card
                    key={table.id}
                    variant="outlined"
                    sx={{ borderWidth: 2, borderColor: color === 'default' ? 'divider' : `${color}.main`, bgcolor: color === 'default' ? 'background.paper' : `${color}.main`, color: color === 'default' ? 'text.primary' : `${color}.contrastText` }}
                  >
                    <CardActionArea onClick={() => click(table)} sx={{ p: 1.25, minHeight: 96 }} aria-label={`${table.number} · ${t(table.status === 'Free' ? 'free' : table.status === 'BillRequested' ? 'billRequested' : 'occupied')}`}>
                      <Stack direction="row" justifyContent="space-between" alignItems="flex-start">
                        <Typography variant="h5" fontWeight={800}>
                          {table.number}
                        </Typography>
                        <Badge color="error" badgeContent={table.awaitingApproval} invisible={!table.awaitingApproval}>
                          {table.waiterCalled ? <NotificationsActiveIcon fontSize="small" titleAccess={t('waiterCalled')} /> : <span />}
                        </Badge>
                      </Stack>
                      {table.tabId ? (
                        <>
                          <Typography variant="caption" display="block">
                            {t('people', { count: table.people ?? 0 })} · {t('minutes', { count: minutesSince(table.openedAt, now) })}
                          </Typography>
                          <Typography fontWeight={700}>{formatMoney(table.total ?? 0)}</Typography>
                        </>
                      ) : (
                        <Typography variant="caption">{t('free')}</Typography>
                      )}
                    </CardActionArea>
                    {table.waiterCalled && (
                      <Button size="small" color="inherit" fullWidth onClick={() => void attendDiningTable(table.id).then(() => tablesQuery.refetch())}>
                        {t('attend')}
                      </Button>
                    )}
                  </Card>
                );
              })}
            </Box>
          </Box>
        );
      })}

      <Box>
        <Stack direction="row" alignItems="center" spacing={1} sx={{ mb: 1 }}>
          <Typography variant="subtitle1" fontWeight={700} sx={{ flex: 1 }}>
            {t('individualTabs')}
          </Typography>
          <Button startIcon={<AddIcon />} onClick={() => setOpening('individual')}>
            {t('newTab')}
          </Button>
        </Stack>
        <Stack direction="row" spacing={1} flexWrap="wrap" useFlexGap>
          {tabs.map((x) => (
            <Button key={x.id} variant="outlined" onClick={() => onOpenTab(x.id)}>
              {x.label} · {formatMoney(x.bill.total)}
            </Button>
          ))}
        </Stack>
      </Box>

      <OpenDialog target={opening} t={t} onClose={() => setOpening(null)} onOpened={(id) => onOpenTab(id)} />
    </Stack>
  );
}

function OpenDialog({ target, t, onClose, onOpened }: { target: DiningTableDto | 'individual' | null; t: T; onClose: () => void; onOpened: (id: string) => void }) {
  const [people, setPeople] = useState(2);
  const [label, setLabel] = useState('');
  const [name, setName] = useState('');
  const [error, setError] = useState<string | null>(null);
  useEffect(() => {
    setPeople(2);
    setLabel('');
    setName('');
    setError(null);
  }, [target]);

  const submit = async () => {
    try {
      const tab = okData(await openTab({ tableId: target && target !== 'individual' ? target.id : null, label: target === 'individual' ? label : null, people, customerName: name || null }));
      if (tab) onOpened(tab.id);
    } catch (e) {
      setError(apiMessage(e, t('error')));
    }
  };

  return (
    <ResponsiveDialog
      open={Boolean(target)}
      title={target === 'individual' ? t('newTab') : t('openTable', { number: target?.number ?? '' })}
      onClose={onClose}
      actions={
        <Button variant="contained" onClick={() => void submit()} disabled={target === 'individual' && !label.trim()}>
          {t('open')}
        </Button>
      }
    >
      <Stack spacing={2} sx={{ minWidth: { sm: 320 } }}>
        {error && <Alert severity="error">{error}</Alert>}
        {target === 'individual' && <TextField label={t('tabNumber')} value={label} onChange={(e) => setLabel(e.target.value)} autoFocus />}
        <TextField type="number" label={t('peopleCount')} value={people} onChange={(e) => setPeople(Math.max(1, Math.min(100, Number(e.target.value) || 1)))} slotProps={{ htmlInput: { min: 1, inputMode: 'numeric' } }} />
        <TextField label={t('customerName')} value={name} onChange={(e) => setName(e.target.value)} />
      </Stack>
    </ResponsiveDialog>
  );
}

/** Editor de áreas e mesas com o QR de cada mesa (F8-FE-01). */
export function TablesSetup() {
  const t = useTranslations('dining');
  const areasQuery = useListDiningAreas();
  const tablesQuery = useListDiningTables();
  const areas = okData(areasQuery.data) ?? [];
  const tables = okData(tablesQuery.data) ?? [];
  const domain = okData(useGetStorefrontAdmin().data)?.primaryDomain ?? '';
  const [areaName, setAreaName] = useState('');
  const [table, setTable] = useState({ areaId: '', number: '', seats: 4 });
  const [qrOf, setQrOf] = useState<DiningTableDto | null>(null);
  const [error, setError] = useState<string | null>(null);

  const run = async (a: () => Promise<unknown>) => {
    try {
      await a();
      setError(null);
      void areasQuery.refetch();
      void tablesQuery.refetch();
    } catch (e) {
      setError(apiMessage(e, t('error')));
    }
  };

  return (
    <Stack spacing={2}>
      {error && <Alert severity="error">{error}</Alert>}
      <Paper variant="outlined" sx={{ p: 2 }}>
        <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1}>
          <TextField size="small" label={t('areaName')} value={areaName} onChange={(e) => setAreaName(e.target.value)} sx={{ flex: 1 }} />
          <Button variant="outlined" disabled={!areaName.trim()} onClick={() => void run(async () => { await createDiningArea({ id: null, name: areaName, order: areas.length }); setAreaName(''); })}>
            {t('newArea')}
          </Button>
        </Stack>
        <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1} sx={{ mt: 1.5 }}>
          <TextField select size="small" label={t('area')} value={table.areaId} onChange={(e) => setTable({ ...table, areaId: e.target.value })} sx={{ minWidth: 160 }}>
            {areas.map((a) => (
              <MenuItem key={a.id} value={a.id}>
                {a.name}
              </MenuItem>
            ))}
          </TextField>
          <TextField size="small" label={t('tableNumber')} value={table.number} onChange={(e) => setTable({ ...table, number: e.target.value })} />
          <TextField size="small" type="number" label={t('seats')} value={table.seats} onChange={(e) => setTable({ ...table, seats: Number(e.target.value) || 1 })} sx={{ width: 100 }} />
          <Button variant="contained" startIcon={<AddIcon />} disabled={!table.areaId || !table.number.trim()} onClick={() => void run(async () => { await createDiningTable({ id: null, areaId: table.areaId, number: table.number, seats: table.seats, isActive: true }); setTable({ ...table, number: '' }); })}>
            {t('newTable')}
          </Button>
        </Stack>
      </Paper>

      {areas.map((a) => (
        <Paper key={a.id} variant="outlined" sx={{ p: 2 }}>
          <Stack direction="row" alignItems="center" sx={{ mb: 1 }}>
            <Typography fontWeight={700} sx={{ flex: 1 }}>
              {a.name}
            </Typography>
            <Button size="small" color="error" onClick={() => void run(() => deleteDiningArea(a.id))}>
              {t('delete')}
            </Button>
          </Stack>
          <Stack direction="row" spacing={1} flexWrap="wrap" useFlexGap>
            {tables
              .filter((x) => x.areaId === a.id)
              .map((x) => (
                <Paper key={x.id} variant="outlined" sx={{ px: 1.5, py: 1, display: 'flex', alignItems: 'center', gap: 1 }}>
                  <Typography fontWeight={700}>{x.number}</Typography>
                  <Typography variant="caption" color="text.secondary">
                    {t('seats')}: {x.seats}
                  </Typography>
                  <IconButton size="small" aria-label={t('qr')} onClick={() => setQrOf(x)}>
                    <QrCode2Icon fontSize="small" />
                  </IconButton>
                  <Button size="small" color="error" onClick={() => void run(() => deleteDiningTable(x.id))}>
                    {t('delete')}
                  </Button>
                </Paper>
              ))}
          </Stack>
        </Paper>
      ))}

      <TableQrDialog table={qrOf} domain={domain} t={t} onClose={() => setQrOf(null)} onRegenerate={(id) => void run(() => regenerateDiningTableQr(id)).then(() => setQrOf(null))} />
    </Stack>
  );
}

function TableQrDialog({ table, domain, t, onClose, onRegenerate }: { table: DiningTableDto | null; domain: string; t: T; onClose: () => void; onRegenerate: (id: string) => void }) {
  const [qr, setQr] = useState<string | null>(null);
  const url = table && domain ? tableUrl(domain, table.qrToken) : null;
  useEffect(() => {
    setQr(null);
    if (url) void QRCode.toDataURL(url, { width: 420, margin: 1, errorCorrectionLevel: 'M' }).then(setQr);
  }, [url]);

  const print = () => {
    const w = window.open('', '_blank');
    if (!w || !qr || !table) return;
    w.document.write(`<html><body style="font-family:sans-serif;text-align:center"><h1>Mesa ${table.number}</h1><img src="${qr}" style="width:70%"/><p>${t('qrHint')}</p><script>window.onload=()=>{window.print();}</script></body></html>`);
    w.document.close();
  };

  return (
    <ResponsiveDialog
      open={Boolean(table)}
      title={`${t('qr')} · ${table?.number ?? ''}`}
      onClose={onClose}
      actions={
        <>
          <Button onClick={() => table && onRegenerate(table.id)}>{t('regenerateQr')}</Button>
          <Button variant="contained" onClick={print} disabled={!qr}>
            {t('printQr')}
          </Button>
        </>
      }
    >
      <Stack spacing={1.5} alignItems="center" sx={{ minWidth: { sm: 360 } }}>
        {qr && <Box component="img" src={qr} alt={t('qr')} sx={{ width: 260, height: 260 }} />}
        <Typography variant="body2" color="text.secondary" textAlign="center">
          {t('qrHint')}
        </Typography>
        {url && (
          <Typography variant="caption" sx={{ wordBreak: 'break-all' }}>
            {url}
          </Typography>
        )}
      </Stack>
    </ResponsiveDialog>
  );
}

/** Taxa de serviço, couvert, aprovação do QR e tempos do KDS. */
export function DiningSettingsPanel() {
  const t = useTranslations('dining');
  const settings = okData(useGetDiningSettings().data);
  const [form, setForm] = useState(settings);
  const [message, setMessage] = useState<{ ok: boolean; text: string } | null>(null);
  useEffect(() => setForm(settings), [settings]);
  if (!form) return <LoadingSkeleton />;

  const save = async () => {
    try {
      await updateDiningSettings(form);
      setMessage({ ok: true, text: t('saved') });
    } catch (e) {
      setMessage({ ok: false, text: apiMessage(e, t('error')) });
    }
  };

  return (
    <Stack spacing={2} sx={{ maxWidth: 480 }}>
      {message && <Alert severity={message.ok ? 'success' : 'error'}>{message.text}</Alert>}
      <TextField type="number" label={t('settingsServiceFee')} value={form.serviceFeePercent} onChange={(e) => setForm({ ...form, serviceFeePercent: Number(e.target.value) })} />
      <MoneyField label={t('settingsCouvert')} value={form.couvertPerPerson} onChange={(v) => setForm({ ...form, couvertPerPerson: v ?? 0 })} />
      <FormControlLabel control={<Switch checked={form.approveQrOrders} onChange={(e) => setForm({ ...form, approveQrOrders: e.target.checked })} />} label={t('settingsApprove')} />
      <Stack direction="row" spacing={1}>
        <TextField type="number" label={t('settingsWarn')} value={form.kdsWarnMinutes} onChange={(e) => setForm({ ...form, kdsWarnMinutes: Number(e.target.value) })} />
        <TextField type="number" label={t('settingsLate')} value={form.kdsLateMinutes} onChange={(e) => setForm({ ...form, kdsLateMinutes: Number(e.target.value) })} />
      </Stack>
      <Box>
        <Button variant="contained" onClick={() => void save()}>
          {t('save')}
        </Button>
      </Box>
    </Stack>
  );
}

/** Praças da cozinha e roteamento por categoria (F8-BE-05) com impressão no caixa (agente). */
export function StationsPanel() {
  const t = useTranslations('dining');
  const query = useListKitchenStations();
  const stations = okData(query.data) ?? [];
  const terminals = okData(useListPosTerminals().data) ?? [];
  const categories = okData(useListCategories().data) ?? [];
  const [editing, setEditing] = useState<Partial<KitchenStationDto> | null>(null);
  const [error, setError] = useState<string | null>(null);

  const save = async () => {
    if (!editing?.name) return;
    const body = { id: null, name: editing.name, isDefault: editing.isDefault ?? false, printTerminalId: editing.printTerminalId ?? null, showOnKds: editing.showOnKds ?? true, categoryIds: editing.categoryIds ?? [], itemIds: editing.itemIds ?? [] };
    try {
      if (editing.id) await updateKitchenStation(editing.id, body);
      else await createKitchenStation(body);
      setEditing(null);
      setError(null);
      void query.refetch();
    } catch (e) {
      setError(apiMessage(e, t('error')));
    }
  };

  return (
    <Stack spacing={2}>
      {stations.length === 0 && <Alert severity="warning">{t('noStations')}</Alert>}
      <Box>
        <Button variant="contained" startIcon={<AddIcon />} onClick={() => setEditing({ showOnKds: true, isDefault: stations.length === 0, categoryIds: [] })}>
          {t('newStation')}
        </Button>
      </Box>
      {stations.map((s) => (
        <Paper key={s.id} variant="outlined" sx={{ p: 2, display: 'flex', alignItems: 'center', gap: 1 }}>
          <Box sx={{ flex: 1 }}>
            <Typography fontWeight={700}>
              {s.name} {s.isDefault ? '★' : ''}
            </Typography>
            <Typography variant="caption" color="text.secondary">
              {[
                s.showOnKds ? t('stationKds') : null,
                s.printTerminalId ? `${t('stationPrinter')}: ${terminals.find((x) => x.id === s.printTerminalId)?.name ?? ''}` : null,
                categories.filter((c) => s.categoryIds.includes(c.id)).map((c) => c.name).join(', ') || null,
              ]
                .filter(Boolean)
                .join(' · ')}
            </Typography>
          </Box>
          <Button size="small" onClick={() => setEditing(s)}>
            {t('edit')}
          </Button>
          <Button size="small" color="error" onClick={() => void deleteKitchenStation(s.id).then(() => query.refetch())}>
            {t('delete')}
          </Button>
        </Paper>
      ))}

      <ResponsiveDialog open={Boolean(editing)} title={editing?.id ? editing.name ?? '' : t('newStation')} onClose={() => setEditing(null)} actions={<Button variant="contained" onClick={() => void save()} disabled={!editing?.name?.trim()}>{t('save')}</Button>}>
        {editing && (
          <Stack spacing={1.5} sx={{ minWidth: { sm: 400 } }}>
            {error && <Alert severity="error">{error}</Alert>}
            <TextField label={t('stationName')} value={editing.name ?? ''} onChange={(e) => setEditing({ ...editing, name: e.target.value })} autoFocus />
            <FormControlLabel control={<Switch checked={editing.isDefault ?? false} onChange={(e) => setEditing({ ...editing, isDefault: e.target.checked })} />} label={t('stationDefault')} />
            <FormControlLabel control={<Switch checked={editing.showOnKds ?? true} onChange={(e) => setEditing({ ...editing, showOnKds: e.target.checked })} />} label={t('stationKds')} />
            <TextField select label={t('stationPrinter')} value={editing.printTerminalId ?? ''} onChange={(e) => setEditing({ ...editing, printTerminalId: e.target.value || null })}>
              <MenuItem value="">{t('noPrinter')}</MenuItem>
              {terminals.map((x) => (
                <MenuItem key={x.id} value={x.id}>
                  {x.name}
                </MenuItem>
              ))}
            </TextField>
            <Typography variant="subtitle2">{t('stationCategories')}</Typography>
            <Box sx={{ display: 'grid', gridTemplateColumns: 'repeat(2, 1fr)' }}>
              {categories.map((c) => (
                <FormControlLabel
                  key={c.id}
                  control={
                    <Checkbox
                      checked={(editing.categoryIds ?? []).includes(c.id)}
                      onChange={(e) => setEditing({ ...editing, categoryIds: e.target.checked ? [...(editing.categoryIds ?? []), c.id] : (editing.categoryIds ?? []).filter((x) => x !== c.id) })}
                    />
                  }
                  label={c.name}
                />
              ))}
            </Box>
          </Stack>
        )}
      </ResponsiveDialog>
    </Stack>
  );
}
