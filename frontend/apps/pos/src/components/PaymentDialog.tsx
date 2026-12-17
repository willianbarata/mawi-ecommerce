'use client';

import DeleteOutlineIcon from '@mui/icons-material/DeleteOutline';
import Alert from '@mui/material/Alert';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import IconButton from '@mui/material/IconButton';
import Stack from '@mui/material/Stack';
import TextField from '@mui/material/TextField';
import ToggleButton from '@mui/material/ToggleButton';
import ToggleButtonGroup from '@mui/material/ToggleButtonGroup';
import Typography from '@mui/material/Typography';
import { applyKey, CpfCnpjField, NumericKeypad, parseKeypad, ResponsiveDialog } from '@mawi/ui';
import { formatMoney } from '@mawi/utils';
import { useEffect, useState } from 'react';
import { addPayment, cashShortcuts, changeAmount, PAYMENT_METHODS, remainingAmount, type Discount, type PaymentEntry, type PaymentMethod } from '@/lib/cart';
import { t } from '@/lib/i18n';

const methodLabel = (m: PaymentMethod) => t(`pos.method${m}` as 'pos.methodCash');

const toKeypad = (v: number) => (v > 0 ? v.toFixed(2).replace('.', ',') : '');

interface PaymentProps {
  open: boolean;
  total: number;
  online: boolean;
  onClose: () => void;
  /** Envia a venda; true quando concluída (online ou na fila do aparelho). */
  onFinish: (payments: PaymentEntry[], document: string | null, change: number) => Promise<boolean>;
}

/** Pagamento (F7-FE-03): formas como botões grandes, teclado numérico, troco em destaque, vários meios na mesma venda. */
export function PaymentDialog({ open, total, online, onClose, onFinish }: PaymentProps) {
  const [payments, setPayments] = useState<PaymentEntry[]>([]);
  const [method, setMethod] = useState<PaymentMethod>('Cash');
  const [typed, setTyped] = useState('');
  // Valor sugerido (total ou o que falta): a primeira tecla digitada começa um valor novo.
  const [suggested, setSuggested] = useState(true);
  const [reference, setReference] = useState('');
  const [document, setDocument] = useState('');
  const [busy, setBusy] = useState(false);

  const remaining = remainingAmount(total, payments);
  const change = changeAmount(payments);

  useEffect(() => {
    if (open) {
      setPayments([]);
      setMethod('Cash');
      setTyped(toKeypad(total));
      setSuggested(true);
      setReference('');
      setDocument('');
    }
  }, [open, total]);

  const launch = () => {
    const value = parseKeypad(typed);
    if (!(value > 0)) return;
    const next = addPayment(total, payments, method, value, reference || undefined);
    setPayments(next);
    setTyped(toKeypad(remainingAmount(total, next)));
    setSuggested(true);
    setReference('');
  };

  const finish = async () => {
    if (remaining > 0 || busy) return;
    setBusy(true);
    const ok = await onFinish(payments, document.replace(/\D/g, '') || null, change);
    setBusy(false);
    if (!ok) setPayments([]);
  };

  const onEnter = () => {
    if (remaining <= 0) void finish();
    else launch();
  };

  const pixBlocked = method === 'Pix' && !online;

  // Enter lança/finaliza mesmo quando o foco saiu do diálogo (ex.: o atalho de nota some ao quitar).
  useEffect(() => {
    if (!open) return;
    const onKey = (e: KeyboardEvent) => {
      if (e.key !== 'Enter' || e.defaultPrevented) return;
      e.preventDefault();
      onEnter();
    };
    window.addEventListener('keydown', onKey);
    return () => window.removeEventListener('keydown', onKey);
  });

  return (
    <ResponsiveDialog
      open={open}
      onClose={onClose}
      title={t('pos.paymentTitle')}
      actions={
        <Button variant="contained" size="large" color="success" disabled={remaining > 0 || busy} onClick={finish} fullWidth>
          {t('pos.finish')}
        </Button>
      }
    >
      <Stack
        spacing={2}
        sx={{ minWidth: { sm: 420 } }}
        onKeyDown={(e) => {
          if (/^\d$/.test(e.key) && (e.target as HTMLElement).tagName !== 'INPUT') {
            setTyped((v) => applyKey(v, e.key, true, suggested));
            setSuggested(false);
          }
        }}
      >
        <Stack direction="row" justifyContent="space-between" alignItems="baseline">
          <Typography color="text.secondary">{t('pos.total')}</Typography>
          <Typography variant="h5" fontWeight={700}>
            {formatMoney(total)}
          </Typography>
        </Stack>

        <Box sx={{ display: 'grid', gridTemplateColumns: { xs: 'repeat(3, 1fr)', sm: 'repeat(5, 1fr)' }, gap: 1 }} role="radiogroup" aria-label={t('pos.paymentTitle')}>
          {PAYMENT_METHODS.map((m) => (
            <Button key={m} role="radio" aria-checked={method === m} variant={method === m ? 'contained' : 'outlined'} onClick={() => setMethod(m)} sx={{ py: 1.25, fontWeight: 700 }}>
              {methodLabel(m)}
            </Button>
          ))}
        </Box>

        {pixBlocked && <Alert severity="warning">{t('pos.pixOffline')}</Alert>}

        <Box sx={{ p: 1.5, border: 1, borderColor: 'divider', borderRadius: 1, textAlign: 'right' }}>
          <Typography variant="caption" color="text.secondary">
            {method === 'Cash' ? t('pos.received') : methodLabel(method)}
          </Typography>
          <Typography variant="h4" fontWeight={800} data-testid="pos-typed">
            {typed ? `R$ ${typed}` : 'R$ 0'}
          </Typography>
        </Box>

        {(method === 'CreditCard' || method === 'DebitCard') && <TextField label={t('pos.reference')} value={reference} onChange={(e) => setReference(e.target.value)} size="small" />}

        <NumericKeypad
          value={typed}
          onChange={(v) => {
            setTyped(v);
            setSuggested(false);
          }}
          replaceNext={suggested}
          decimal
          disabled={remaining <= 0}
          shortcuts={method === 'Cash' && remaining > 0 ? cashShortcuts(remaining).map((v) => ({ label: formatMoney(v), value: toKeypad(v) })) : undefined}
        />
        <Button variant="contained" size="large" disabled={remaining <= 0 || pixBlocked || !(parseKeypad(typed) > 0)} onClick={launch}>
          {t('pos.addPayment', { method: methodLabel(method) })}
        </Button>

        {payments.length > 0 && (
          <Stack spacing={0.5}>
            <Typography variant="subtitle2">{t('pos.payments')}</Typography>
            {payments.map((p, i) => (
              <Stack key={i} direction="row" alignItems="center" justifyContent="space-between">
                <Typography>
                  {methodLabel(p.method)}
                  {p.reference ? ` · ${p.reference}` : ''}
                </Typography>
                <Stack direction="row" alignItems="center">
                  <Typography fontWeight={600}>{formatMoney(p.received ?? p.amount)}</Typography>
                  <IconButton size="small" aria-label={t('pos.remove')} onClick={() => setPayments((ps) => ps.filter((_, j) => j !== i))}>
                    <DeleteOutlineIcon fontSize="small" />
                  </IconButton>
                </Stack>
              </Stack>
            ))}
          </Stack>
        )}

        <Stack direction="row" justifyContent="space-between" alignItems="baseline">
          <Typography variant="h6">{remaining > 0 ? t('pos.remaining') : t('pos.change')}</Typography>
          <Typography variant="h4" fontWeight={800} color={remaining > 0 ? 'error.main' : 'success.main'} data-testid="pos-remaining">
            {formatMoney(remaining > 0 ? remaining : change)}
          </Typography>
        </Stack>

        <CpfCnpjField label={t('pos.customerDocument')} value={document} onChange={setDocument} size="small" />
      </Stack>
    </ResponsiveDialog>
  );
}

interface DiscountProps {
  open: boolean;
  value?: Discount;
  onClose: () => void;
  onApply: (d: Discount | undefined) => void;
}

/** Desconto no total (% ou R$); acima do limite do caixa o servidor pede o PIN do supervisor (CA-POS-06). */
export function DiscountDialog({ open, value, onClose, onApply }: DiscountProps) {
  const [mode, setMode] = useState<'percent' | 'amount'>('percent');
  const [typed, setTyped] = useState('');
  const [reason, setReason] = useState('');

  useEffect(() => {
    if (open) {
      setMode(value?.amount != null ? 'amount' : 'percent');
      setTyped(value?.amount != null ? toKeypad(value.amount) : value?.percent != null ? String(value.percent).replace('.', ',') : '');
      setReason(value?.reason ?? '');
    }
  }, [open, value]);

  const number = parseKeypad(typed);
  const apply = () => {
    if (!(number > 0) || !reason.trim()) return;
    onApply(mode === 'percent' ? { percent: Math.min(100, number), reason: reason || undefined } : { amount: number, reason: reason || undefined });
  };

  return (
    <ResponsiveDialog
      open={open}
      onClose={onClose}
      title={t('pos.discountTitle')}
      actions={
        <>
          {value && <Button onClick={() => onApply(undefined)}>{t('pos.removeDiscount')}</Button>}
          <Button variant="contained" onClick={apply} disabled={!(number > 0) || !reason.trim()}>
            {t('pos.apply')}
          </Button>
        </>
      }
    >
      <Stack spacing={2} sx={{ minWidth: { sm: 360 } }}>
        <ToggleButtonGroup exclusive fullWidth value={mode} onChange={(_, m: 'percent' | 'amount' | null) => m && setMode(m)}>
          <ToggleButton value="percent">{t('pos.discountPercent')}</ToggleButton>
          <ToggleButton value="amount">{t('pos.discountAmount')}</ToggleButton>
        </ToggleButtonGroup>
        <Typography variant="h4" fontWeight={800} textAlign="right">
          {mode === 'percent' ? `${typed || '0'} %` : `R$ ${typed || '0'}`}
        </Typography>
        <NumericKeypad value={typed} onChange={setTyped} decimal />
        <TextField label={t('pos.discountReason')} value={reason} onChange={(e) => setReason(e.target.value)} required />
      </Stack>
    </ResponsiveDialog>
  );
}
