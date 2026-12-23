'use client';

import AccountBalanceWalletOutlinedIcon from '@mui/icons-material/AccountBalanceWalletOutlined';
import Alert from '@mui/material/Alert';
import Button from '@mui/material/Button';
import Card from '@mui/material/Card';
import CardContent from '@mui/material/CardContent';
import Stack from '@mui/material/Stack';
import Typography from '@mui/material/Typography';
import { ApiError, disconnectPaymentAccount, okData, startPaymentAuthorization, useGetPaymentAccount } from '@mawi/api-client';
import { LoadingSkeleton, ResponsiveDialog, StatusChip } from '@mawi/ui';
import { formatDate } from '@mawi/utils';
import { useTranslations } from 'next-intl';
import { useState } from 'react';

/** Conexão da conta Mercado Pago da empresa (F3-FE-08): o lojista autoriza no site do Mercado Pago e volta para cá. */
export function MercadoPagoCard() {
  const t = useTranslations('paymentAccount');
  const query = useGetPaymentAccount();
  const account = okData(query.data);
  const [busy, setBusy] = useState(false);
  const [confirming, setConfirming] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const run = async (work: () => Promise<void>) => {
    setBusy(true);
    setError(null);
    try {
      await work();
    } catch (e) {
      setError(e instanceof ApiError ? e.message : t('error'));
      setBusy(false);
    }
  };
  const connect = () =>
    run(async () => {
      const res = okData(await startPaymentAuthorization());
      if (!res) throw new Error();
      window.location.assign(res.url);
    });
  const disconnect = () =>
    run(async () => {
      setConfirming(false);
      await disconnectPaymentAccount();
      await query.refetch();
      setBusy(false);
    });

  const forbidden = query.error instanceof ApiError && query.error.status === 403;
  const connected = account?.status === 'Connected';
  const attention = account?.status === 'NeedsAttention';

  return (
    <Card variant="outlined">
      <CardContent>
        <Stack direction="row" spacing={1.5} alignItems="center" flexWrap="wrap" useFlexGap sx={{ mb: 1 }}>
          <AccountBalanceWalletOutlinedIcon color="primary" />
          <Typography variant="subtitle1" sx={{ fontWeight: 600 }}>{t('title')}</Typography>
          {account && <StatusChip label={t(connected ? 'connected' : attention ? 'needsAttention' : 'disconnected')} tone={connected ? 'success' : attention ? 'warning' : 'neutral'} />}
        </Stack>
        {query.isLoading && <LoadingSkeleton />}
        {query.isError && <Alert severity={forbidden ? 'info' : 'error'}>{t(forbidden ? 'ownerOnly' : 'error')}</Alert>}
        {account && (
          <Stack spacing={2}>
            {error && <Alert severity="error">{error}</Alert>}
            {connected || attention ? (
              <Stack spacing={0.5}>
                <Typography>{t('account', { id: account.accountId ?? '' })}</Typography>
                {account.connectedAt && <Typography variant="body2" color="text.secondary">{t('since', { date: formatDate(account.connectedAt) })}</Typography>}
              </Stack>
            ) : (
              <Typography variant="body2" color="text.secondary">{t('intro')}</Typography>
            )}
            {attention && <Alert severity="warning">{t('needsAttentionHint')}</Alert>}
            {(connected || attention) && !account.liveMode && <Alert severity="info">{t('test')}</Alert>}
            {!connected && !attention && <Alert severity="info">{t(account.available ? 'notConnectedHint' : 'unavailable')}</Alert>}
            <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1}>
              {!connected && account.available && <Button variant="contained" disabled={busy} onClick={connect}>{t(attention ? 'reconnect' : 'connect')}</Button>}
              {(connected || attention) && <Button color="error" disabled={busy} onClick={() => setConfirming(true)}>{t('disconnect')}</Button>}
            </Stack>
          </Stack>
        )}
      </CardContent>
      {confirming && (
        <ResponsiveDialog
          open
          title={t('disconnectTitle')}
          onClose={() => setConfirming(false)}
          actions={
            <>
              <Button onClick={() => setConfirming(false)}>{t('cancel')}</Button>
              <Button color="error" variant="contained" onClick={disconnect}>{t('disconnect')}</Button>
            </>
          }
        >
          <Typography>{t('disconnectText')}</Typography>
        </ResponsiveDialog>
      )}
    </Card>
  );
}
