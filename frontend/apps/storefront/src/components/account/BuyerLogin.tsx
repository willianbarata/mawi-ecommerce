'use client';

import Alert from '@mui/material/Alert';
import Button from '@mui/material/Button';
import Stack from '@mui/material/Stack';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import { ApiError, okData, publicBuyerSendCode, publicBuyerVerifyCode } from '@orbe/api-client';
import { useState } from 'react';
import { setBuyer, type BuyerSession } from '@/lib/browser';
import { t } from '@/lib/i18n';
import { useCart } from '../cart/CartProvider';

function message(e: unknown): string {
  if (e instanceof ApiError) {
    if (e.code === 'auth.invalid_recipient') return t('account.invalidRecipient');
    if (e.code === 'auth.too_many_codes') return t('account.tooManyCodes');
    if (e.code === 'auth.invalid_code' || e.code === 'auth.code_not_found') return t('account.invalidCode');
  }
  return t('account.genericError');
}

/** Login sem senha (F4-FE-05): e-mail ou celular → código de 6 dígitos. O carrinho anônimo passa para o comprador. */
export function BuyerLogin({ onLogin }: { onLogin: (session: BuyerSession) => void }) {
  const { storefrontId, token } = useCart();
  const [recipient, setRecipient] = useState('');
  const [code, setCode] = useState('');
  const [sent, setSent] = useState(false);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  async function send() {
    setBusy(true);
    setError(null);
    try {
      await publicBuyerSendCode({ storefrontId, recipient: recipient.trim(), channel: recipient.includes('@') ? 'Email' : 'WhatsApp' });
      setSent(true);
      setCode('');
    } catch (e) {
      setError(message(e));
    } finally {
      setBusy(false);
    }
  }

  async function verify() {
    setBusy(true);
    setError(null);
    try {
      const auth = okData(await publicBuyerVerifyCode({ storefrontId, recipient: recipient.trim(), code: code.trim(), sessionToken: token() }));
      if (!auth) throw new Error('empty');
      const session: BuyerSession = { token: auth.token, customerId: auth.customerId, name: auth.name, email: auth.email, phone: auth.phone };
      setBuyer(storefrontId, session);
      onLogin(session);
    } catch (e) {
      setError(message(e));
    } finally {
      setBusy(false);
    }
  }

  return (
    <Stack spacing={2} component="form" onSubmit={(e) => (e.preventDefault(), void (sent ? verify() : send()))}>
      {error && <Alert severity="error">{error}</Alert>}
      {!sent ? (
        <>
          <TextField
            label={t('account.recipient')}
            value={recipient}
            onChange={(e) => setRecipient(e.target.value)}
            autoComplete="email tel"
            inputProps={{ inputMode: 'email' }}
            required
            fullWidth
          />
          <Button type="submit" variant="contained" size="large" disabled={busy || recipient.trim().length < 5}>
            {busy ? t('account.sending') : t('account.sendCode')}
          </Button>
        </>
      ) : (
        <>
          <Typography variant="body2" color="text.secondary" role="status">
            {t('account.codeSent', { recipient: recipient.trim() })}
          </Typography>
          <TextField
            label={t('account.code')}
            value={code}
            onChange={(e) => setCode(e.target.value.replace(/\D/g, '').slice(0, 6))}
            autoComplete="one-time-code"
            inputProps={{ inputMode: 'numeric', pattern: '[0-9]*', maxLength: 6 }}
            autoFocus
            required
            fullWidth
          />
          <Button type="submit" variant="contained" size="large" disabled={busy || code.length !== 6}>
            {busy ? t('account.verifying') : t('account.verify')}
          </Button>
          <Stack direction="row" spacing={1} justifyContent="space-between">
            <Button size="small" onClick={() => (setSent(false), setError(null))}>
              {t('account.changeRecipient')}
            </Button>
            <Button size="small" disabled={busy} onClick={() => void send()}>
              {t('account.resend')}
            </Button>
          </Stack>
        </>
      )}
    </Stack>
  );
}
