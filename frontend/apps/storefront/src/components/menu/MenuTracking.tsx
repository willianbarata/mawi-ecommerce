'use client';

import ContentCopyIcon from '@mui/icons-material/ContentCopy';
import Alert from '@mui/material/Alert';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Card from '@mui/material/Card';
import CardContent from '@mui/material/CardContent';
import CircularProgress from '@mui/material/CircularProgress';
import Container from '@mui/material/Container';
import Divider from '@mui/material/Divider';
import Stack from '@mui/material/Stack';
import Step from '@mui/material/Step';
import StepLabel from '@mui/material/StepLabel';
import Stepper from '@mui/material/Stepper';
import Typography from '@mui/material/Typography';
import { getPublicMenuOrder, okData, type PublicOrderTrackingDto } from '@mawi/api-client';
import { EmptyState } from '@mawi/ui';
import { formatDateTime, formatMoney, formatTime } from '@mawi/utils';
import NextLink from 'next/link';
import QRCode from 'qrcode';
import { useEffect, useState } from 'react';
import '@/lib/browser';
import { t } from '@/lib/i18n';

const POLL_MS = 5000;
const FINAL = ['Completed', 'Rejected', 'Canceled'];

type Status = keyof typeof STATUS_KEYS;

const STATUS_KEYS = {
  AwaitingPayment: 'menu.status.AwaitingPayment',
  New: 'menu.status.New',
  Preparing: 'menu.status.Preparing',
  Ready: 'menu.status.Ready',
  OutForDelivery: 'menu.status.OutForDelivery',
  Completed: 'menu.status.Completed',
  Rejected: 'menu.status.Rejected',
  Canceled: 'menu.status.Canceled',
} as const;

const PAYMENT_KEYS = {
  OnlinePix: 'menu.payOnlinePix',
  CashOnDelivery: 'menu.payCash',
  CardOnDelivery: 'menu.payCard',
  PixOnDelivery: 'menu.payPixOnDelivery',
} as const;

/** Acompanhamento do pedido do cardápio (F5-BE-09/F5-FE-03): atualiza sozinho até concluir. */
export function MenuTracking({ token }: { token: string }) {
  const [order, setOrder] = useState<PublicOrderTrackingDto | null>(null);
  const [missing, setMissing] = useState(false);
  const [qr, setQr] = useState<string | null>(null);
  const [copied, setCopied] = useState(false);

  useEffect(() => {
    let alive = true;
    let timer: ReturnType<typeof setTimeout>;
    const load = async () => {
      try {
        const res = okData(await getPublicMenuOrder(token));
        if (!alive) return;
        if (!res) return setMissing(true);
        setOrder(res);
        if (!FINAL.includes(res.status)) timer = setTimeout(load, POLL_MS);
      } catch {
        if (alive) setMissing(true);
      }
    };
    void load();
    return () => {
      alive = false;
      clearTimeout(timer);
    };
  }, [token]);

  useEffect(() => {
    if (order?.pixCode) void QRCode.toDataURL(order.pixCode, { width: 240, margin: 1, errorCorrectionLevel: 'M' }).then(setQr);
  }, [order?.pixCode]);

  if (missing) return <EmptyState title={t('order.notFound')} />;
  if (!order) {
    return (
      <Box sx={{ display: 'grid', placeItems: 'center', py: 10 }}>
        <CircularProgress />
      </Box>
    );
  }

  const steps: Status[] = order.type === 'Delivery' ? ['New', 'Preparing', 'Ready', 'OutForDelivery', 'Completed'] : ['New', 'Preparing', 'Ready', 'Completed'];
  const activeStep = Math.max(0, steps.indexOf(order.status as Status));
  const closed = order.status === 'Rejected' || order.status === 'Canceled';
  const label = (s: Status) => (s === 'Completed' && order.type === 'Pickup' ? t('menu.pickedUp') : s === 'Ready' && order.type === 'Pickup' ? t('menu.pickupReady') : t(STATUS_KEYS[s]));

  return (
    <Container maxWidth="sm" sx={{ py: 3 }}>
      <Typography variant="h5" component="h1" fontWeight={700}>
        {t('menu.trackTitle', { number: order.number })}
      </Typography>
      <Typography color="text.secondary" gutterBottom>
        {t(STATUS_KEYS[order.status as Status] ?? 'menu.status.New')}
      </Typography>

      {order.status === 'AwaitingPayment' && order.pixCode && (
        <Card variant="outlined" sx={{ my: 2 }}>
          <CardContent>
            <Stack spacing={1.5} alignItems="center">
              <Typography fontWeight={700}>{t('menu.trackPix')}</Typography>
              {qr && <Box component="img" src={qr} alt={t('order.payWithPix')} sx={{ width: 220, height: 220 }} />}
              <Typography variant="body2" color="text.secondary" textAlign="center">
                {t('order.pixInstructions')}
              </Typography>
              <Button
                variant="contained"
                startIcon={<ContentCopyIcon />}
                onClick={() => {
                  void navigator.clipboard.writeText(order.pixCode!);
                  setCopied(true);
                }}
              >
                {copied ? t('order.copied') : t('order.copy')}
              </Button>
              <Typography variant="caption">{t('order.waiting')}</Typography>
            </Stack>
          </CardContent>
        </Card>
      )}

      {closed ? (
        <Alert severity="error" sx={{ my: 2 }}>
          <Typography fontWeight={700}>{order.status === 'Rejected' ? t('menu.trackRejected') : t('menu.trackCanceled')}</Typography>
          {order.cancelReason && t('menu.trackReason', { reason: order.cancelReason })}
        </Alert>
      ) : (
        order.status !== 'AwaitingPayment' && (
          <Card variant="outlined" sx={{ my: 2 }}>
            <CardContent>
              <Stepper activeStep={order.status === 'Completed' ? steps.length : activeStep} orientation="vertical">
                {steps.map((s) => {
                  const at = order.history.find((h) => h.status === s)?.at;
                  return (
                    <Step key={s}>
                      <StepLabel optional={at ? <Typography variant="caption">{formatTime(at)}</Typography> : undefined}>{label(s)}</StepLabel>
                    </Step>
                  );
                })}
              </Stepper>
              {order.scheduledFor && <Typography sx={{ mt: 1 }}>{t('menu.trackScheduled', { date: formatDateTime(order.scheduledFor) })}</Typography>}
              {order.estimatedFrom && order.estimatedTo && order.status !== 'Completed' && (
                <Typography fontWeight={700} sx={{ mt: 1 }}>
                  {t('menu.trackEstimate', { from: formatTime(order.estimatedFrom), to: formatTime(order.estimatedTo) })}
                </Typography>
              )}
              {order.courierName && <Typography sx={{ mt: 1 }}>{t('menu.trackCourier', { name: order.courierName })}</Typography>}
              {order.status === 'Completed' && <Typography sx={{ mt: 1 }}>{t('menu.trackDone')}</Typography>}
            </CardContent>
          </Card>
        )
      )}

      <Card variant="outlined">
        <CardContent>
          <Stack spacing={1} divider={<Divider flexItem />}>
            {order.lines.map((l, i) => (
              <Stack key={i} direction="row" spacing={1}>
                <Typography sx={{ minWidth: 28 }}>{l.quantity}x</Typography>
                <Box sx={{ flex: 1 }}>
                  <Typography fontWeight={600}>{l.name}</Typography>
                  {l.options && (
                    <Typography variant="body2" color="text.secondary">
                      {l.options}
                    </Typography>
                  )}
                  {l.notes && <Typography variant="caption">{l.notes}</Typography>}
                </Box>
                <Typography>{formatMoney(l.total)}</Typography>
              </Stack>
            ))}
          </Stack>
          <Divider sx={{ my: 1 }} />
          {order.deliveryFee > 0 && <Typography variant="body2">{t('menu.deliveryFee')}: {formatMoney(order.deliveryFee)}</Typography>}
          {order.discount > 0 && <Typography variant="body2">{t('menu.discount')}: − {formatMoney(order.discount)}</Typography>}
          <Typography fontWeight={700}>
            {t('menu.total')}: {formatMoney(order.total)}
          </Typography>
          <Typography variant="body2" color="text.secondary">
            {t('menu.paymentLabel', { method: t(PAYMENT_KEYS[order.paymentMethod as keyof typeof PAYMENT_KEYS] ?? 'menu.payment') })}
            {order.changeFor ? ` · ${t('menu.changeLabel', { value: formatMoney(order.changeFor) })}` : ''}
          </Typography>
        </CardContent>
      </Card>

      {!FINAL.includes(order.status) && (
        <Typography variant="caption" color="text.secondary" display="block" sx={{ mt: 2, textAlign: 'center' }}>
          {t('menu.trackUpdating')}
        </Typography>
      )}
      <Button component={NextLink} href="/cardapio" fullWidth sx={{ mt: 2 }}>
        {t('menu.orderAgain')}
      </Button>
    </Container>
  );
}
