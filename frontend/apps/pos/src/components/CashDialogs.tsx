'use client';

import Alert from '@mui/material/Alert';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Chip from '@mui/material/Chip';
import List from '@mui/material/List';
import ListItem from '@mui/material/ListItem';
import ListItemText from '@mui/material/ListItemText';
import Stack from '@mui/material/Stack';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import { addPosCashMovement, cancelPosSale, closePosSession, listPosSessionSales, okData, type CashSessionDto, type PosSaleListItemDto } from '@orbe/api-client';
import { EmptyState, LoadingSkeleton, MoneyField, ResponsiveDialog } from '@orbe/ui';
import { formatMoney } from '@orbe/utils';
import { useEffect, useState } from 'react';
import { countedTotal, DENOMINATIONS } from '@/lib/cart';
import { t } from '@/lib/i18n';
import { errorCode, errorMessage, paymentMethodLabel } from '@/lib/pos';

type AskSupervisor = (reason: string) => Promise<string | null>;

/** Sangria e suprimento (F7-FE-06); acima do limite o servidor pede o PIN do supervisor. */
export function MovementDialog({
  open,
  kind,
  terminalId,
  askSupervisor,
  onClose,
  onDone,
}: {
  open: boolean;
  kind: 'withdrawal' | 'supply';
  terminalId: string;
  askSupervisor: AskSupervisor;
  onClose: () => void;
  onDone: (s: CashSessionDto) => void;
}) {
  const [amount, setAmount] = useState<number | null>(null);
  const [reason, setReason] = useState('');
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const title = kind === 'supply' ? t('pos.movementSupply') : t('pos.movementWithdrawal');

  useEffect(() => {
    if (open) {
      setAmount(null);
      setReason('');
      setError(null);
    }
  }, [open]);

  const submit = async (supervisorToken: string | null = null): Promise<void> => {
    if (!amount || !reason.trim()) return;
    setBusy(true);
    setError(null);
    try {
      const s = okData(await addPosCashMovement(terminalId, { kind, amount, reason: reason.trim(), supervisorToken }));
      if (s) onDone(s);
    } catch (e) {
      if (errorCode(e) === 'pos.supervisor_required' && !supervisorToken) {
        const token = await askSupervisor(`${title} · ${formatMoney(amount)}`);
        if (token) return submit(token);
      } else {
        setError(errorMessage(e, t('pos.error')));
      }
    } finally {
      setBusy(false);
    }
  };

  return (
    <ResponsiveDialog
      open={open}
      onClose={onClose}
      title={title}
      actions={
        <Button variant="contained" onClick={() => void submit()} disabled={busy || !amount || !reason.trim()}>
          {title}
        </Button>
      }
    >
      <Stack spacing={2} sx={{ minWidth: { sm: 360 } }}>
        {error && <Alert severity="error">{error}</Alert>}
        <MoneyField label={t('pos.movementAmount')} value={amount} onChange={setAmount} autoFocus />
        <TextField label={t('pos.movementReason')} value={reason} onChange={(e) => setReason(e.target.value)} required />
      </Stack>
    </ResponsiveDialog>
  );
}

/** Vendas do caixa (docs/33 §6.6): número, total, offline e cancelamento com motivo. */
export function SalesDialog({ open, terminalId, onClose }: { open: boolean; terminalId: string; onClose: () => void }) {
  const [sales, setSales] = useState<PosSaleListItemDto[] | null>(null);
  const [canceling, setCanceling] = useState<PosSaleListItemDto | null>(null);
  const [reason, setReason] = useState('');
  const [error, setError] = useState<string | null>(null);

  const load = () =>
    listPosSessionSales(terminalId)
      .then((r) => setSales(okData(r) ?? []))
      .catch(() => setSales([]));

  useEffect(() => {
    if (open) {
      setSales(null);
      setError(null);
      void load();
    }
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [open, terminalId]);

  const cancel = async () => {
    if (!canceling || !reason.trim()) return;
    try {
      await cancelPosSale(terminalId, canceling.orderId, { reason: reason.trim() });
      setCanceling(null);
      setReason('');
      void load();
    } catch (e) {
      setError(errorMessage(e, t('pos.error')));
    }
  };

  return (
    <ResponsiveDialog open={open} onClose={onClose} title={t('pos.sales')}>
      <Box sx={{ minWidth: { sm: 420 } }}>
        {error && <Alert severity="error" sx={{ mb: 1 }}>{error}</Alert>}
        {!sales ? (
          <LoadingSkeleton rows={4} />
        ) : sales.length === 0 ? (
          <EmptyState title={t('pos.noSales')} />
        ) : (
          <List dense>
            {sales.map((s) => (
              <ListItem
                key={s.clientId}
                secondaryAction={
                  !s.canceled && (
                    <Button size="small" color="error" onClick={() => setCanceling(s)}>
                      {t('pos.cancelSale')}
                    </Button>
                  )
                }
              >
                <ListItemText
                  primary={
                    <Stack direction="row" spacing={1} alignItems="center">
                      <span>#{s.number}</span>
                      <strong>{formatMoney(s.total)}</strong>
                      {s.offline && <Chip size="small" label={t('pos.offlineTag')} />}
                      {s.canceled && <Chip size="small" color="error" label={t('pos.canceled')} />}
                    </Stack>
                  }
                  secondary={new Date(s.soldAt).toLocaleTimeString('pt-BR')}
                />
              </ListItem>
            ))}
          </List>
        )}
        {canceling && (
          <Stack spacing={1} sx={{ mt: 2 }}>
            <Typography fontWeight={600}>
              {t('pos.cancelSale')} #{canceling.number}
            </Typography>
            <TextField label={t('pos.cancelReason')} value={reason} onChange={(e) => setReason(e.target.value)} autoFocus />
            <Stack direction="row" spacing={1}>
              <Button onClick={() => setCanceling(null)}>{t('common.cancel')}</Button>
              <Button variant="contained" color="error" disabled={!reason.trim()} onClick={cancel}>
                {t('pos.cancelSale')}
              </Button>
            </Stack>
          </Stack>
        )}
      </Box>
    </ResponsiveDialog>
  );
}

/** Fechamento com conferência cega (F7-FE-06 / CA-POS-04): conta por cédula, a diferença só aparece depois. */
export function CloseSessionDialog({ open, terminalId, onClose, onClosed }: { open: boolean; terminalId: string; onClose: () => void; onClosed: () => void }) {
  const [count, setCount] = useState<Record<string, number>>({});
  const [result, setResult] = useState<CashSessionDto | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  useEffect(() => {
    if (open) {
      setCount({});
      setResult(null);
      setError(null);
    }
  }, [open]);

  const submit = async () => {
    setBusy(true);
    setError(null);
    try {
      const closed = okData(
        await closePosSession(terminalId, {
          count: DENOMINATIONS.filter((d) => (count[String(d)] ?? 0) > 0).map((d) => ({ denomination: d, quantity: count[String(d)]! })),
          blind: true,
          notes: null,
        }),
      );
      if (closed) setResult(closed);
    } catch (e) {
      setError(errorMessage(e, t('pos.error')));
    } finally {
      setBusy(false);
    }
  };

  const finish = () => {
    onClose();
    onClosed();
  };

  if (result) {
    const diff = result.difference ?? 0;
    return (
      <ResponsiveDialog open={open} onClose={finish} title={t('pos.closedTitle')} actions={<Button variant="contained" onClick={finish}>{t('pos.openNew')}</Button>}>
        <Stack spacing={1.5} sx={{ minWidth: { sm: 360 } }}>
          <Row label={t('pos.expected')} value={formatMoney(result.expectedCash ?? 0)} />
          <Row label={t('pos.counted')} value={formatMoney(result.countedCash ?? 0)} />
          <Row label={t('pos.difference')} value={formatMoney(diff)} tone={diff < 0 ? 'error.main' : diff > 0 ? 'warning.main' : 'success.main'} />
          <Alert severity={diff < 0 ? 'error' : diff > 0 ? 'warning' : 'success'} data-testid="pos-close-result">
            {diff < 0 ? t('pos.shortage', { value: formatMoney(-diff) }) : diff > 0 ? t('pos.overage', { value: formatMoney(diff) }) : t('pos.balanced')}
          </Alert>
          {result.totals.map((m) => (
            <Row key={m.method} label={paymentMethodLabel(m.method)} value={formatMoney(m.amount)} />
          ))}
        </Stack>
      </ResponsiveDialog>
    );
  }

  return (
    <ResponsiveDialog
      open={open}
      onClose={onClose}
      title={t('pos.closeTitle')}
      actions={
        <Button variant="contained" color="error" onClick={submit} disabled={busy}>
          {t('pos.closeCash')}
        </Button>
      }
    >
      <Stack spacing={1.5} sx={{ minWidth: { sm: 380 } }}>
        <Typography variant="body2" color="text.secondary">
          {t('pos.closeHint')}
        </Typography>
        {error && <Alert severity="error">{error}</Alert>}
        <Box sx={{ display: 'grid', gridTemplateColumns: 'repeat(2, 1fr)', gap: 1 }}>
          {DENOMINATIONS.map((d) => (
            <TextField
              key={d}
              size="small"
              type="number"
              label={formatMoney(d)}
              value={count[String(d)] ?? ''}
              onChange={(e) => setCount((c) => ({ ...c, [String(d)]: Math.max(0, Math.floor(Number(e.target.value) || 0)) }))}
              slotProps={{ htmlInput: { min: 0, inputMode: 'numeric' } }}
            />
          ))}
        </Box>
        <Row label={t('pos.counted')} value={formatMoney(countedTotal(count))} />
      </Stack>
    </ResponsiveDialog>
  );
}

function Row({ label, value, tone }: { label: string; value: string; tone?: string }) {
  return (
    <Stack direction="row" justifyContent="space-between">
      <Typography color="text.secondary">{label}</Typography>
      <Typography fontWeight={700} color={tone}>
        {value}
      </Typography>
    </Stack>
  );
}
