'use client';

import Alert from '@mui/material/Alert';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import CircularProgress from '@mui/material/CircularProgress';
import LinearProgress from '@mui/material/LinearProgress';
import Stack from '@mui/material/Stack';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import CheckCircleIcon from '@mui/icons-material/CheckCircle';
import ContentCopyIcon from '@mui/icons-material/ContentCopy';
import { ApiError, createPixCharge, getCharge, okData, simulateChargePaid, type ChargeDto } from '@mawi/api-client';
import { ResponsiveDialog } from '@mawi/ui';
import { formatMoney } from '@mawi/utils';
import { useTranslations } from 'next-intl';
import QRCode from 'qrcode';
import { useCallback, useEffect, useRef, useState } from 'react';

/** mm:ss até o vencimento (nunca negativo). */
export function remaining(expiresAt: string, now: number): string {
  const seconds = Math.max(0, Math.floor((new Date(expiresAt).getTime() - now) / 1000));
  return `${String(Math.floor(seconds / 60)).padStart(2, '0')}:${String(seconds % 60).padStart(2, '0')}`;
}

/**
 * Cobrança Pix do pedido (F3-FE-04): QR Code, copia e cola, contador e confirmação automática.
 * A confirmação vem do PSP (RN-PAY-01) — a tela só consulta. No PSP de testes há o botão "Simular pagamento".
 */
export function PixPaymentDialog({ orderId, onClose, onPaid }: { orderId: string; onClose: () => void; onPaid: () => void }) {
  const t = useTranslations('paymentAccount');
  const [askEmail, setAskEmail] = useState(false);
  const [email, setEmail] = useState('');
  const [charge, setCharge] = useState<ChargeDto | null>(null);
  const [qr, setQr] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [copied, setCopied] = useState(false);
  const [now, setNow] = useState(() => Date.now());
  const onPaidRef = useRef(onPaid);
  onPaidRef.current = onPaid;

  const issue = useCallback(async (payerEmail: string | null) => {
    setError(null);
    try {
      const c = okData(await createPixCharge({ orderId, payerEmail }));
      if (!c) return;
      setAskEmail(false);
      setCharge(c);
      if (c.pixCode) setQr(await QRCode.toDataURL(c.pixCode, { width: 280, margin: 1, errorCorrectionLevel: 'M' }));
    } catch (e) {
      // O Mercado Pago exige o e-mail de quem paga (RN-PAY-20): pergunta só quando a API pede.
      if (e instanceof ApiError && e.code === 'payments.payer_email_required') setAskEmail(true);
      else setError(e instanceof ApiError ? e.message : 'Não foi possível gerar o Pix.');
    }
  }, [orderId]);

  useEffect(() => {
    void issue(null);
  }, [issue]);

  // Relógio do contador e consulta da confirmação.
  useEffect(() => {
    if (!charge || charge.status !== 'Pending') return;
    const tick = setInterval(() => setNow(Date.now()), 1000);
    const poll = setInterval(async () => {
      try {
        const updated = okData(await getCharge(charge.id));
        if (updated && updated.status !== charge.status) setCharge(updated);
      } catch {
        // tenta de novo no próximo ciclo
      }
    }, 2000);
    return () => {
      clearInterval(tick);
      clearInterval(poll);
    };
  }, [charge]);

  useEffect(() => {
    if (charge?.status === 'Paid') onPaidRef.current();
  }, [charge?.status]);

  const copy = async () => {
    if (!charge?.pixCode) return;
    try {
      await navigator.clipboard.writeText(charge.pixCode);
      setCopied(true);
      setTimeout(() => setCopied(false), 2000);
    } catch {
      setError('Não foi possível copiar o código Pix. Selecione e copie o texto acima.');
    }
  };

  const simulate = async () => {
    if (!charge) return;
    try {
      const updated = okData(await simulateChargePaid(charge.id));
      if (updated) setCharge(updated);
    } catch (e) {
      setError(e instanceof ApiError ? e.message : 'Não foi possível simular.');
    }
  };

  const paid = charge?.status === 'Paid';
  const expired = charge?.status === 'Expired';

  return (
    <ResponsiveDialog
      open
      title={paid ? 'Pagamento confirmado' : 'Cobrar no Pix'}
      onClose={onClose}
      actions={
        paid ? <Button variant="contained" onClick={onClose}>Fechar</Button> : (
          <>
            {charge?.canSimulate && charge.status === 'Pending' && <Button color="secondary" onClick={simulate}>Simular pagamento (teste)</Button>}
            <Button onClick={onClose}>Fechar</Button>
          </>
        )
      }
    >
      <Stack spacing={2} sx={{ alignItems: 'center', textAlign: 'center', minWidth: { sm: 360 }, py: 1 }}>
        {error && <Alert severity="error" sx={{ width: '100%' }}>{error}</Alert>}
        {!charge && askEmail && (
          <Stack component="form" spacing={2} sx={{ width: '100%' }} onSubmit={(e) => (e.preventDefault(), void issue(email.trim()))}>
            <TextField type="email" required autoFocus fullWidth label={t('payerEmail')} helperText={t('payerEmailHint')} value={email} onChange={(e) => setEmail(e.target.value)} />
            <Button type="submit" variant="contained">{t('generatePix')}</Button>
          </Stack>
        )}
        {!charge && !error && !askEmail && <CircularProgress aria-label="Gerando Pix" />}
        {charge && paid && (
          <>
            <CheckCircleIcon color="success" sx={{ fontSize: 72 }} />
            <Typography variant="h5">{formatMoney(charge.amount)}</Typography>
            <Typography color="text.secondary">Pix recebido. O pedido já está marcado como pago.</Typography>
          </>
        )}
        {charge && !paid && (
          <>
            <Typography variant="h5">{formatMoney(charge.amount)}</Typography>
            {qr && (
              <Box component="img" src={qr} alt="QR Code do Pix" sx={{ width: 240, height: 240, opacity: expired ? 0.25 : 1, borderRadius: 1, border: 1, borderColor: 'divider' }} />
            )}
            {expired ? (
              <Alert severity="warning">Este Pix venceu. Feche e gere um novo.</Alert>
            ) : (
              <>
                <Typography variant="body2" color="text.secondary">Aponte a câmera do app do banco ou use o copia e cola.</Typography>
                <Stack direction="row" spacing={1} sx={{ width: '100%' }}>
                  <TextField size="small" value={charge.pixCode ?? ''} slotProps={{ htmlInput: { readOnly: true, 'aria-label': 'Pix copia e cola', style: { fontFamily: 'monospace', fontSize: 12 } } }} />
                  <Button variant="outlined" startIcon={<ContentCopyIcon />} onClick={copy} sx={{ flexShrink: 0 }}>{copied ? 'Copiado!' : 'Copiar'}</Button>
                </Stack>
                <Box sx={{ width: '100%' }}>
                  <LinearProgress />
                  <Typography variant="caption" color="text.secondary">Aguardando pagamento · vence em {remaining(charge.expiresAt, now)}</Typography>
                </Box>
              </>
            )}
            {charge.canSimulate && <Typography variant="caption" color="text.secondary">Ambiente de testes: nenhum dinheiro é movimentado.</Typography>}
          </>
        )}
      </Stack>
    </ResponsiveDialog>
  );
}
