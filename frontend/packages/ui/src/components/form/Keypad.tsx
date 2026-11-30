'use client';

import Alert from '@mui/material/Alert';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Stack from '@mui/material/Stack';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import BackspaceIcon from '@mui/icons-material/BackspaceOutlined';
import { ptBR } from '@orbe/i18n';
import { useEffect, useState } from 'react';
import { ResponsiveDialog } from '../layout/Page';

export interface NumericKeypadProps {
  /** Texto digitado (só dígitos e, quando permitido, uma vírgula). */
  value: string;
  onChange: (value: string) => void;
  /** Permite vírgula decimal (valores em dinheiro). */
  decimal?: boolean;
  /** Teclas extras de atalho, ex.: notas de R$ 50/100 no troco. */
  shortcuts?: { label: string; value: string }[];
  disabled?: boolean;
  /**
   * O valor atual é só uma sugestão (ex.: o total a pagar): a primeira tecla começa um valor novo
   * em vez de completar o sugerido — como num caixa de verdade.
   */
  replaceNext?: boolean;
}

/** Aplica uma tecla ao texto do teclado numérico. */
export function applyKey(value: string, key: string, decimal: boolean, replace = false): string {
  if (replace && (key === 'back' || key === ',' || /^\d$/.test(key))) return key === 'back' ? '' : applyKey('', key, decimal);
  if (key === 'back') return value.slice(0, -1);
  if (key === 'clear') return '';
  if (key === ',') return !decimal || value.includes(',') ? value : (value || '0') + ',';
  if (!/^\d$/.test(key)) return value;
  const [, cents] = value.split(',');
  if (cents !== undefined && cents.length >= 2) return value;
  return value === '0' ? key : value + key;
}

/** "43,7" → 43.7 (NaN quando vazio). */
export const parseKeypad = (value: string): number => (value ? Number(value.replace(',', '.')) : Number.NaN);

/** Teclado numérico grande para toque (PDV, PIN, troco) — docs/50 §3 / F7-FE-03. */
export function NumericKeypad({ value, onChange, decimal = false, shortcuts, disabled, replaceNext = false }: NumericKeypadProps) {
  const keys = ['7', '8', '9', '4', '5', '6', '1', '2', '3', decimal ? ',' : 'clear', '0', 'back'];
  return (
    <Stack spacing={1}>
      {shortcuts && shortcuts.length > 0 && (
        <Stack direction="row" spacing={1}>
          {shortcuts.map((s) => (
            <Button key={s.label} variant="outlined" fullWidth disabled={disabled} onClick={() => onChange(s.value)}>
              {s.label}
            </Button>
          ))}
        </Stack>
      )}
      <Box sx={{ display: 'grid', gridTemplateColumns: 'repeat(3, 1fr)', gap: 1 }}>
        {keys.map((k) => (
          <Button
            key={k}
            variant={/^\d$/.test(k) ? 'contained' : 'outlined'}
            color={/^\d$/.test(k) ? 'inherit' : 'primary'}
            disabled={disabled}
            onClick={() => onChange(applyKey(value, k, decimal, replaceNext))}
            aria-label={k === 'back' ? ptBR.keypad.backspace : k === 'clear' ? ptBR.keypad.clear : k}
            sx={{ minHeight: 52, fontSize: 22, fontWeight: 700 }}
          >
            {k === 'back' ? <BackspaceIcon /> : k === 'clear' ? 'C' : k}
          </Button>
        ))}
      </Box>
    </Stack>
  );
}

export interface SupervisorAuthDialogProps {
  open: boolean;
  /** O que está sendo autorizado (ex.: "Desconto de 25%"). */
  reason?: string;
  onClose: () => void;
  /** Valida o PIN no servidor; devolve false (ou lança) quando o PIN não autoriza. */
  onSubmit: (pin: string) => Promise<boolean>;
}

/** PIN do supervisor para liberar uma ação acima do limite do operador (F7-FE-04 / CA-POS-06). */
export function SupervisorAuthDialog({ open, reason, onClose, onSubmit }: SupervisorAuthDialogProps) {
  const [pin, setPin] = useState('');
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState(false);

  useEffect(() => {
    if (open) {
      setPin('');
      setError(false);
    }
  }, [open]);

  const submit = async () => {
    if (pin.length < 4 || busy) return;
    setBusy(true);
    setError(false);
    try {
      const ok = await onSubmit(pin);
      if (!ok) setError(true);
    } catch {
      setError(true);
    } finally {
      setBusy(false);
      setPin('');
    }
  };

  return (
    <ResponsiveDialog
      open={open}
      onClose={onClose}
      title={ptBR.keypad.supervisorTitle}
      actions={
        <Button variant="contained" size="large" onClick={submit} disabled={pin.length < 4 || busy}>
          {ptBR.keypad.authorize}
        </Button>
      }
    >
      <Stack spacing={2} sx={{ minWidth: { sm: 320 } }}>
        {reason && <Typography fontWeight={600}>{reason}</Typography>}
        <Typography variant="body2" color="text.secondary">
          {ptBR.keypad.supervisorHint}
        </Typography>
        {error && <Alert severity="error">{ptBR.keypad.supervisorDenied}</Alert>}
        <TextField
          type="password"
          value={pin}
          label={ptBR.keypad.pin}
          autoFocus
          onChange={(e) => setPin(e.target.value.replace(/\D/g, '').slice(0, 8))}
          onKeyDown={(e) => {
            if (e.key === 'Enter') void submit();
          }}
          slotProps={{ htmlInput: { inputMode: 'numeric', autoComplete: 'off', 'aria-label': ptBR.keypad.pin } }}
        />
        <NumericKeypad value={pin} onChange={(v) => setPin(v.slice(0, 8))} disabled={busy} />
      </Stack>
    </ResponsiveDialog>
  );
}
