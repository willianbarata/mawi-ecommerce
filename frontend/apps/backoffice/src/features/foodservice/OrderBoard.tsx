'use client';

import NotificationsActiveIcon from '@mui/icons-material/NotificationsActive';
import NotificationsOffIcon from '@mui/icons-material/NotificationsOff';
import OpenInNewIcon from '@mui/icons-material/OpenInNew';
import PrintIcon from '@mui/icons-material/Print';
import TwoWheelerIcon from '@mui/icons-material/TwoWheeler';
import Alert from '@mui/material/Alert';
import Badge from '@mui/material/Badge';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Card from '@mui/material/Card';
import CardActions from '@mui/material/CardActions';
import CardContent from '@mui/material/CardContent';
import Chip from '@mui/material/Chip';
import Divider from '@mui/material/Divider';
import MenuItem from '@mui/material/MenuItem';
import Paper from '@mui/material/Paper';
import Stack from '@mui/material/Stack';
import Tab from '@mui/material/Tab';
import Tabs from '@mui/material/Tabs';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import useMediaQuery from '@mui/material/useMediaQuery';
import { useTheme } from '@mui/material/styles';
import {
  acceptFoodOrder,
  assignFoodOrderCourier,
  cancelFoodOrder,
  completeFoodOrder,
  dispatchFoodOrder,
  markFoodOrderReady,
  okData,
  rejectFoodOrder,
  setFoodserviceOperation,
  simulateChargePaid,
  useGetFoodserviceOperation,
  useListCouriers,
  useListFoodOrders,
  type FoodOrderDto,
} from '@mawi/api-client';
import { EmptyState, LoadingSkeleton, PageHeader, ResponsiveDialog } from '@mawi/ui';
import { formatDateTime, formatMoney } from '@mawi/utils';
import { useTranslations } from 'next-intl';
import { useEffect, useMemo, useRef, useState } from 'react';
import { apiMessage, useStore } from '@/features/storefront/store';
import { can } from '@/lib/permissions';
import { COLUMNS, groupByColumn, menuUrl, minutesSince, newArrivals, ringing, ticketHtml, toCollect, type Column } from './board';

const POLL_MS = 3000;

/** Alarme curto gerado no navegador (sem arquivo de áudio): toca a cada 2 s enquanto houver pedido novo. */
function useAlarm(active: boolean, enabled: boolean) {
  const ctx = useRef<AudioContext | null>(null);
  useEffect(() => {
    if (!active || !enabled) return;
    const beep = () => {
      try {
        ctx.current ??= new AudioContext();
        const audio = ctx.current;
        [0, 0.25].forEach((offset) => {
          const osc = audio.createOscillator();
          const gain = audio.createGain();
          osc.frequency.value = 880;
          gain.gain.setValueAtTime(0.25, audio.currentTime + offset);
          gain.gain.exponentialRampToValueAtTime(0.001, audio.currentTime + offset + 0.2);
          osc.connect(gain).connect(audio.destination);
          osc.start(audio.currentTime + offset);
          osc.stop(audio.currentTime + offset + 0.2);
        });
      } catch {
        // Navegador sem áudio: o destaque visual continua.
      }
    };
    beep();
    const timer = setInterval(beep, 2000);
    return () => clearInterval(timer);
  }, [active, enabled]);
}

/** Painel de pedidos do cardápio (F5-FE-04): kanban com alarme, aceite, tempo, impressão e entregador. */
export function OrderBoard({ permissions }: { permissions: string[] }) {
  const t = useTranslations('food');
  const theme = useTheme();
  const desktop = useMediaQuery(theme.breakpoints.up('md'));
  const query = useListFoodOrders(undefined, { query: { refetchInterval: POLL_MS, refetchIntervalInBackground: true } });
  const operation = useGetFoodserviceOperation({ query: { refetchInterval: 30000 } });
  const couriers = (okData(useListCouriers().data) ?? []).filter((c) => c.isActive);
  const { store } = useStore();
  const orders = useMemo(() => okData(query.data) ?? [], [query.data]);
  const columns = groupByColumn(orders);
  const [sound, setSound] = useState(false);
  const [tab, setTab] = useState<Column>('New');
  const [now, setNow] = useState(() => new Date());
  const [fresh, setFresh] = useState<Set<string>>(new Set());
  const seen = useRef<Set<string> | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [closing, setClosing] = useState<{ order: FoodOrderDto; action: 'reject' | 'cancel' } | null>(null);
  const settings = okData(operation.data);
  const manage = can(permissions, 'foodservice.orders.manage');

  useAlarm(ringing(orders), sound);

  useEffect(() => {
    const timer = setInterval(() => setNow(new Date()), 30000);
    return () => clearInterval(timer);
  }, []);

  // Destaca os pedidos que acabaram de chegar (a primeira carga não conta como novidade).
  useEffect(() => {
    if (!query.data) return;
    if (seen.current) {
      const arrived = newArrivals(seen.current, orders);
      if (arrived.length) setFresh((f) => new Set([...f, ...arrived]));
    }
    seen.current = new Set(orders.map((o) => o.id));
  }, [query.data, orders]);

  const run = async (call: () => Promise<unknown>) => {
    setError(null);
    try {
      await call();
      await query.refetch();
    } catch (e) {
      setError(apiMessage(e, t('empty')));
    }
  };

  const print = (order: FoodOrderDto) => {
    const w = window.open('', '_blank', 'width=420,height=640');
    if (!w) return;
    w.document.write(
      ticketHtml(order, store?.name ?? '', {
        title: t('ticketTitle', { number: order.number }),
        delivery: t('deliveryTag'),
        pickup: t('pickupTag'),
        payment: t(`payment.${order.paymentMethod as 'OnlinePix'}`),
        changeFor: order.changeFor ? t('changeFor', { value: formatMoney(order.changeFor) }) : '',
        total: t('totalLabel'),
        deliveryFee: t('deliveryFeeLabel'),
        toCollect: t('toCollect', { value: formatMoney(toCollect(order)) }),
        paid: t('paidTag'),
      }),
    );
    w.document.close();
  };

  const toggleStore = () =>
    settings && run(() => setFoodserviceOperation({ storePaused: !settings.storePaused, deliveryPaused: settings.deliveryPaused, pauseMessage: settings.pauseMessage, prepTimeMinMinutes: null, prepTimeMaxMinutes: null }).then(() => operation.refetch()));
  const toggleDelivery = () =>
    settings && run(() => setFoodserviceOperation({ storePaused: settings.storePaused, deliveryPaused: !settings.deliveryPaused, pauseMessage: settings.pauseMessage, prepTimeMinMinutes: null, prepTimeMaxMinutes: null }).then(() => operation.refetch()));

  const title: Record<Column, string> = { New: t('columnNew'), Preparing: t('columnPreparing'), Ready: t('columnReady'), OutForDelivery: t('columnOutForDelivery'), Done: t('columnDone') };

  const card = (o: FoodOrderDto) => {
    const minutes = minutesSince(o, now);
    const collect = toCollect(o);
    return (
      <Card
        key={o.id}
        variant="outlined"
        sx={{ borderColor: o.late ? 'error.main' : fresh.has(o.id) ? 'warning.main' : 'divider', borderWidth: o.late || fresh.has(o.id) ? 2 : 1 }}
        onMouseEnter={() => fresh.has(o.id) && setFresh((f) => new Set([...f].filter((x) => x !== o.id)))}
      >
        <CardContent sx={{ pb: 1 }}>
          <Stack direction="row" alignItems="center" spacing={1}>
            <Typography variant="h6" sx={{ flex: 1 }}>
              #{o.number}
            </Typography>
            <Chip size="small" label={o.type === 'Delivery' ? t('deliveryTag') : t('pickupTag')} color={o.type === 'Delivery' ? 'primary' : 'default'} />
            <Typography variant="caption" color={o.late ? 'error' : 'text.secondary'}>
              {t('minutesAgo', { min: minutes })}
            </Typography>
          </Stack>
          {o.late && <Alert severity="error" sx={{ py: 0, my: 0.5 }}>{t('late')}</Alert>}
          {o.scheduledFor && <Chip size="small" color="info" sx={{ mt: 0.5 }} label={t('scheduledTag', { date: formatDateTime(o.scheduledFor) })} />}
          <Typography fontWeight={600} sx={{ mt: 0.5 }}>
            {o.customerName}
          </Typography>
          <Typography variant="body2" color="text.secondary">
            {o.customerPhone}
          </Typography>
          {o.address && (
            <Typography variant="body2">
              {o.address.street}, {o.address.number} · {o.address.district}
              {o.address.reference ? ` · ${t('reference', { reference: o.address.reference })}` : ''}
            </Typography>
          )}
          <Divider sx={{ my: 1 }} />
          {o.lines.map((l, i) => (
            <Box key={i} sx={{ mb: 0.5 }}>
              <Typography variant="body2" fontWeight={600}>
                {l.quantity}x {l.name}
              </Typography>
              {l.options && (
                <Typography variant="caption" color="text.secondary" display="block">
                  {l.options}
                </Typography>
              )}
              {l.notes && (
                <Typography variant="caption" color="error" fontWeight={700} display="block">
                  {t('notes', { notes: l.notes })}
                </Typography>
              )}
            </Box>
          ))}
          {o.notes && (
            <Typography variant="caption" color="error" fontWeight={700} display="block">
              {t('notes', { notes: o.notes })}
            </Typography>
          )}
          <Divider sx={{ my: 1 }} />
          <Stack direction="row" spacing={1} flexWrap="wrap" useFlexGap>
            <Typography fontWeight={700}>{t('total', { value: formatMoney(o.total) })}</Typography>
            <Chip size="small" variant="outlined" label={t(`payment.${o.paymentMethod as 'OnlinePix'}`)} />
            {o.paid ? <Chip size="small" color="success" label={t('paidTag')} /> : collect > 0 && <Chip size="small" color="warning" label={t('toCollect', { value: formatMoney(collect) })} />}
            {o.changeFor && <Chip size="small" variant="outlined" label={t('changeFor', { value: formatMoney(o.changeFor) })} />}
          </Stack>
          {o.cancelReason && (
            <Typography variant="caption" color="text.secondary" display="block" sx={{ mt: 0.5 }}>
              {o.cancelReason}
            </Typography>
          )}
          {o.type === 'Delivery' && manage && ['New', 'Preparing', 'Ready'].includes(o.status) && (
            <TextField
              select
              size="small"
              fullWidth
              sx={{ mt: 1 }}
              label={t('assignCourier')}
              value={o.courierId ?? ''}
              onChange={(e) => run(() => assignFoodOrderCourier(o.id, { courierId: e.target.value }))}
              helperText={couriers.length === 0 ? t('noCouriers') : undefined}
            >
              {couriers.map((c) => (
                <MenuItem key={c.id} value={c.id}>
                  {c.name}
                </MenuItem>
              ))}
            </TextField>
          )}
          {o.courierName && o.status === 'OutForDelivery' && <Stack direction="row" spacing={1} alignItems="center" sx={{ mt: 1 }}><TwoWheelerIcon fontSize="small" /><Typography variant="body2">{o.courierName}</Typography></Stack>}
        </CardContent>
        {manage && (
          <CardActions sx={{ flexWrap: 'wrap', gap: 1, px: 2, pb: 2 }}>
            {o.status === 'New' && (
              <>
                <Button variant="contained" onClick={() => run(() => acceptFoodOrder(o.id))}>
                  {t('accept')}
                </Button>
                <Button color="error" onClick={() => setClosing({ order: o, action: 'reject' })}>
                  {t('reject')}
                </Button>
              </>
            )}
            {o.status === 'Preparing' && (
              <Button variant="contained" onClick={() => run(() => markFoodOrderReady(o.id))}>
                {t('ready')}
              </Button>
            )}
            {o.status === 'Ready' && o.type === 'Delivery' && (
              <Button variant="contained" disabled={!o.courierId} onClick={() => run(() => dispatchFoodOrder(o.id))}>
                {t('dispatch')}
              </Button>
            )}
            {((o.status === 'Ready' && o.type === 'Pickup') || o.status === 'OutForDelivery') && (
              <Button variant="contained" color="success" onClick={() => run(() => completeFoodOrder(o.id))}>
                {o.type === 'Pickup' ? t('completePickup') : t('complete')}
              </Button>
            )}
            <Button startIcon={<PrintIcon />} onClick={() => print(o)}>
              {t('print')}
            </Button>
            {['Preparing', 'Ready', 'OutForDelivery'].includes(o.status) && (
              <Button color="error" size="small" onClick={() => setClosing({ order: o, action: 'cancel' })}>
                {t('cancel')}
              </Button>
            )}
          </CardActions>
        )}
      </Card>
    );
  };

  const awaiting = useListFoodOrders({ scope: 'day' }, { query: { refetchInterval: 10000 } });
  const pix = (okData(awaiting.data) ?? []).filter((o) => o.status === 'AwaitingPayment');

  return (
    <Box>
      <PageHeader
        title={t('board')}
        actions={
          <Stack direction="row" spacing={1} flexWrap="wrap" useFlexGap>
            <Button variant={sound ? 'contained' : 'outlined'} color={sound ? 'success' : 'warning'} startIcon={sound ? <NotificationsActiveIcon /> : <NotificationsOffIcon />} onClick={() => setSound((s) => !s)}>
              {sound ? t('soundOn') : t('enableSound')}
            </Button>
            {manage && settings && (
              <>
                <Button variant="outlined" color={settings.storePaused ? 'success' : 'error'} onClick={toggleStore}>
                  {settings.storePaused ? t('resumeStore') : t('pauseStore')}
                </Button>
                <Button variant="outlined" onClick={toggleDelivery}>
                  {settings.deliveryPaused ? t('resumeDelivery') : t('pauseDelivery')}
                </Button>
              </>
            )}
            {store && (
              <Button href={menuUrl(store.primaryDomain)} target="_blank" rel="noopener" endIcon={<OpenInNewIcon />}>
                {t('openStoreLink')}
              </Button>
            )}
          </Stack>
        }
      />
      {settings?.storePaused && <Alert severity="warning" sx={{ mb: 2 }}>{t('pausedBanner')}</Alert>}
      {error && <Alert severity="error" sx={{ mb: 2 }} onClose={() => setError(null)}>{error}</Alert>}
      {pix.length > 0 && (
        <Paper variant="outlined" sx={{ p: 1.5, mb: 2 }}>
          <Typography variant="subtitle2" gutterBottom>
            {t('awaitingPix')}
          </Typography>
          <Stack direction="row" spacing={1} flexWrap="wrap" useFlexGap>
            {pix.map((o) => (
              <Chip
                key={o.id}
                label={`#${o.number} · ${o.customerName} · ${formatMoney(o.total)}`}
                onDelete={o.chargeId && manage ? () => run(() => simulateChargePaid(o.chargeId!).then(() => awaiting.refetch())) : undefined}
                deleteIcon={o.chargeId && manage ? <Typography variant="caption" sx={{ px: 1 }}>{t('simulatePix')}</Typography> : undefined}
              />
            ))}
          </Stack>
        </Paper>
      )}
      {query.isLoading ? (
        <LoadingSkeleton variant="cards" />
      ) : desktop ? (
        <Box sx={{ display: 'grid', gridTemplateColumns: 'repeat(5, minmax(220px, 1fr))', gap: 2, overflowX: 'auto', alignItems: 'start' }}>
          {COLUMNS.map((c) => (
            <Paper key={c} variant="outlined" sx={{ p: 1.5, bgcolor: c === 'New' && columns.New.length > 0 ? 'warning.light' : 'background.default', minHeight: 200 }}>
              <Typography variant="subtitle1" fontWeight={700} gutterBottom>
                {title[c]} ({columns[c].length})
              </Typography>
              <Stack spacing={1.5}>{columns[c].length ? columns[c].map(card) : <Typography variant="body2" color="text.secondary">{t('empty')}</Typography>}</Stack>
            </Paper>
          ))}
        </Box>
      ) : (
        <>
          <Tabs value={tab} onChange={(_, v: Column) => setTab(v)} variant="scrollable" allowScrollButtonsMobile sx={{ mb: 2 }}>
            {COLUMNS.map((c) => (
              <Tab
                key={c}
                value={c}
                label={
                  <Badge color={c === 'New' ? 'error' : 'primary'} badgeContent={columns[c].length} max={99}>
                    <Box sx={{ pr: 1.5 }}>{title[c]}</Box>
                  </Badge>
                }
              />
            ))}
          </Tabs>
          <Stack spacing={1.5}>{columns[tab].length ? columns[tab].map(card) : <EmptyState title={t('empty')} />}</Stack>
        </>
      )}
      {closing && <CloseDialog order={closing.order} action={closing.action} onClose={() => setClosing(null)} onDone={() => query.refetch()} />}
    </Box>
  );
}

function CloseDialog({ order, action, onClose, onDone }: { order: FoodOrderDto; action: 'reject' | 'cancel'; onClose: () => void; onDone: () => void }) {
  const t = useTranslations('food');
  const [reason, setReason] = useState('');
  const [error, setError] = useState<string | null>(null);
  const confirm = async () => {
    try {
      if (action === 'reject') await rejectFoodOrder(order.id, { reason });
      else await cancelFoodOrder(order.id, { reason });
      onDone();
      onClose();
    } catch (e) {
      setError(apiMessage(e, t('empty')));
    }
  };
  return (
    <ResponsiveDialog
      open
      title={action === 'reject' ? t('rejectTitle', { number: order.number }) : t('cancelTitle', { number: order.number })}
      onClose={onClose}
      actions={
        <Button color="error" variant="contained" disabled={reason.trim().length < 3} onClick={confirm}>
          {action === 'reject' ? t('reject') : t('cancel')}
        </Button>
      }
    >
      <TextField autoFocus fullWidth multiline minRows={2} label={t('rejectReason')} value={reason} onChange={(e) => setReason(e.target.value)} sx={{ mt: 1, minWidth: { sm: 400 } }} />
      {error && <Alert severity="error" sx={{ mt: 1 }}>{error}</Alert>}
    </ResponsiveDialog>
  );
}
