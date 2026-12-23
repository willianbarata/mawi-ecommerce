'use client';

import CheckCircleIcon from '@mui/icons-material/CheckCircle';
import ContentCopyIcon from '@mui/icons-material/ContentCopy';
import WhatsAppIcon from '@mui/icons-material/WhatsApp';
import Alert from '@mui/material/Alert';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Card from '@mui/material/Card';
import CardContent from '@mui/material/CardContent';
import CircularProgress from '@mui/material/CircularProgress';
import Container from '@mui/material/Container';
import Stack from '@mui/material/Stack';
import Typography from '@mui/material/Typography';
import { ApiError, okData, publicCheckoutRetryPayment, publicCheckoutStatus, type CheckoutStatusDto } from '@mawi/api-client';
import { EmptyState } from '@mawi/ui';
import { formatMoney, formatTime } from '@mawi/utils';
import NextLink from 'next/link';
import QRCode from 'qrcode';
import { useEffect, useState } from 'react';
import '@/lib/browser';
import { trackPurchaseOnce } from '@/lib/analytics';
import { t } from '@/lib/i18n';

interface Saved {
  number: number | null;
  whatsAppUrl: string | null;
}

const POLL_MS = 5000;

/** Obrigado/acompanhamento (F4-FE-05): Pix com QR Code e copia e cola, atualizado até o pagamento cair. */
export function OrderView({ sessionId }: { sessionId: string }) {
  const [status, setStatus] = useState<CheckoutStatusDto | null>(null);
  const [missing, setMissing] = useState(false);
  const [saved, setSaved] = useState<Saved | null>(null);
  const [qr, setQr] = useState<string | null>(null);
  const [copied, setCopied] = useState(false);
  const [now, setNow] = useState(() => Date.now());
  const [retrying, setRetrying] = useState(false);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    const raw = window.sessionStorage.getItem(`mawi.order.${sessionId}`);
    if (raw) setSaved(JSON.parse(raw) as Saved);
  }, [sessionId]);

  useEffect(() => {
    let alive = true;
    let timer: ReturnType<typeof setTimeout>;
    let loaded = false;
    const load = async () => {
      setNow(Date.now());
      try {
        const res = okData(await publicCheckoutStatus(sessionId));
        if (!alive) return;
        if (!res) return setMissing(true);
        loaded = true;
        setStatus(res);
        if (res.paymentMethod === 'pix' && res.status === 'Processing') timer = setTimeout(load, POLL_MS);
      } catch {
        if (!alive) return;
        // Internet oscilou no meio da espera: continua consultando, sem dizer que o pedido sumiu.
        if (loaded) timer = setTimeout(load, POLL_MS);
        else setMissing(true);
      }
    };
    void load();
    return () => {
      alive = false;
      clearTimeout(timer);
    };
  }, [sessionId]);

  // F4-FE-07: compra conta quando o pagamento é confirmado, uma vez por pedido.
  useEffect(() => {
    if (status?.status === 'Completed') trackPurchaseOnce(sessionId, String(saved?.number ?? status.orderId ?? sessionId), status.totalAmount);
  }, [status, saved, sessionId]);

  useEffect(() => {
    if (status?.pixCopyPaste) void QRCode.toDataURL(status.pixCopyPaste, { width: 260, margin: 1, errorCorrectionLevel: 'M' }).then(setQr);
  }, [status?.pixCopyPaste]);

  if (missing) return <EmptyState title={t('order.notFound')} />;
  if (!status) {
    return (
      <Box sx={{ display: 'grid', placeItems: 'center', py: 10 }}>
        <CircularProgress />
      </Box>
    );
  }

  const paid = status.status === 'Completed';
  const canceled = status.status === 'Canceled';
  const waitingPix = !paid && !canceled && status.paymentMethod === 'pix';
  const expired = waitingPix && Boolean(status.pixCopyPaste) && new Date(status.expiresAt).getTime() <= now;

  /** Mesmo pedido, novo código (CA-PAY-28). */
  const retry = async () => {
    setRetrying(true);
    setError(null);
    try {
      const res = okData(await publicCheckoutRetryPayment(sessionId));
      if (res) {
        setNow(Date.now());
        setCopied(false);
        setStatus(res);
      }
    } catch (e) {
      setError(e instanceof ApiError ? (e.problem.detail ?? t('order.pixFailed')) : t('order.pixFailed'));
    } finally {
      setRetrying(false);
    }
  };
  const copy = async () => {
    await navigator.clipboard.writeText(status.pixCopyPaste ?? '');
    setCopied(true);
  };

  return (
    <Container maxWidth="sm" sx={{ py: { xs: 3, md: 6 } }}>
      <Card variant="outlined">
        <CardContent sx={{ textAlign: 'center', p: { xs: 3, md: 4 } }}>
          {saved?.number && (
            <Typography variant="overline" color="text.secondary">
              {t('order.title', { number: saved.number })}
            </Typography>
          )}
          <Typography variant="h5" component="h1" fontWeight={700} gutterBottom>
            {paid ? t('order.paid') : canceled ? t('order.canceled') : t('order.received')}
          </Typography>
          <Typography variant="h4" color="primary" fontWeight={800} sx={{ mb: 2 }}>
            {formatMoney(status.totalAmount)}
          </Typography>

          {paid && (
            <Stack alignItems="center" spacing={1}>
              <CheckCircleIcon color="success" sx={{ fontSize: 64 }} />
              <Typography color="text.secondary">{t('order.paidHint')}</Typography>
            </Stack>
          )}

          {canceled && <Alert severity="warning">{t('order.canceledHint')}</Alert>}

          {waitingPix && (expired || !status.pixCopyPaste) && (
            <Stack spacing={2}>
              <Alert severity="warning">{error ?? t(expired ? 'order.pixExpired' : 'order.pixFailed')}</Alert>
              <Button variant="contained" size="large" fullWidth disabled={retrying} onClick={retry}>
                {retrying ? t('order.retrying') : t('order.retryPix')}
              </Button>
            </Stack>
          )}

          {waitingPix && !expired && status.pixCopyPaste && (
            <Stack spacing={2} alignItems="center">
              <Typography fontWeight={600}>{t('order.payWithPix')}</Typography>
              {qr && <Box component="img" src={qr} alt="QR Code Pix" sx={{ width: 240, height: 240 }} />}
              <Typography variant="body2" color="text.secondary">
                {t('order.pixInstructions')}
              </Typography>
              <Box sx={{ width: '100%', p: 1.5, bgcolor: 'action.hover', borderRadius: 1, fontFamily: 'monospace', fontSize: 12, wordBreak: 'break-all', textAlign: 'left' }}>
                {status.pixCopyPaste}
              </Box>
              <Button variant="contained" size="large" fullWidth startIcon={<ContentCopyIcon />} onClick={copy}>
                {copied ? t('order.copied') : t('order.copy')}
              </Button>
              <Stack direction="row" spacing={1} alignItems="center">
                <CircularProgress size={16} />
                <Typography variant="body2" color="text.secondary">
                  {t('order.waiting')} · {t('order.expiresAt', { time: formatTime(status.expiresAt) })}
                </Typography>
              </Stack>
            </Stack>
          )}

          {status.paymentMethod === 'whatsapp' && (
            <Stack spacing={2} alignItems="center">
              <Typography color="text.secondary">{t('order.whatsappSent')}</Typography>
              {saved?.whatsAppUrl && (
                <Button variant="contained" color="success" size="large" startIcon={<WhatsAppIcon />} href={saved.whatsAppUrl} target="_blank" rel="noopener">
                  {t('order.openWhatsapp')}
                </Button>
              )}
            </Stack>
          )}

          <Button component={NextLink} href="/" sx={{ mt: 3 }}>
            {t('order.backToStore')}
          </Button>
        </CardContent>
      </Card>
    </Container>
  );
}
