'use client';

import Alert from '@mui/material/Alert';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Card from '@mui/material/Card';
import CardContent from '@mui/material/CardContent';
import Chip from '@mui/material/Chip';
import CircularProgress from '@mui/material/CircularProgress';
import Container from '@mui/material/Container';
import Stack from '@mui/material/Stack';
import Typography from '@mui/material/Typography';
import type { MessageKey } from '@mawi/i18n';
import { ApiError, okData, publicBuyerOrders, type BuyerOrderDto } from '@mawi/api-client';
import { EmptyState } from '@mawi/ui';
import { formatMoney } from '@mawi/utils';
import { useEffect, useState } from 'react';
import { clearBuyer, getBuyer, type BuyerSession } from '@/lib/browser';
import { t } from '@/lib/i18n';
import { useCart } from '../cart/CartProvider';
import { BuyerLogin } from './BuyerLogin';

const statusLabel = (status: string) => {
  const key = `orderStatus.${status}` as MessageKey;
  const label = t(key);
  return label === key ? status : label;
};

/** Minha conta (F4-FE-05): login por código e pedidos do comprador nesta loja. */
export function AccountView() {
  const { storefrontId } = useCart();
  const [session, setSession] = useState<BuyerSession | null | undefined>(undefined);
  const [orders, setOrders] = useState<BuyerOrderDto[] | null>(null);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => setSession(getBuyer(storefrontId)), [storefrontId]);

  useEffect(() => {
    if (!session) return;
    let alive = true;
    setOrders(null);
    setError(null);
    publicBuyerOrders({ headers: { Authorization: `Bearer ${session.token}` } })
      .then((res) => alive && setOrders(okData(res) ?? []))
      .catch((e: unknown) => {
        if (!alive) return;
        if (e instanceof ApiError && e.status === 401) {
          clearBuyer(storefrontId);
          setSession(null);
          setError(t('account.sessionExpired'));
        } else setError(t('account.loadError'));
      });
    return () => {
      alive = false;
    };
  }, [session, storefrontId]);

  const logout = () => {
    clearBuyer(storefrontId);
    setSession(null);
    setOrders(null);
  };

  return (
    <Container maxWidth="sm" sx={{ py: { xs: 3, md: 5 } }}>
      <Typography variant="h4" component="h1" fontWeight={700} gutterBottom>
        {t('account.title')}
      </Typography>
      {error && (
        <Alert severity="warning" sx={{ mb: 2 }}>
          {error}
        </Alert>
      )}

      {session === undefined ? null : session === null ? (
        <Card variant="outlined">
          <CardContent>
            <Typography variant="h6" component="h2">
              {t('account.loginTitle')}
            </Typography>
            <Typography color="text.secondary" sx={{ mb: 2 }}>
              {t('account.loginHint')}
            </Typography>
            <BuyerLogin onLogin={(s) => (setError(null), setSession(s))} />
          </CardContent>
        </Card>
      ) : (
        <Stack spacing={3}>
          <Stack direction="row" alignItems="center" spacing={2}>
            <Box sx={{ flex: 1, minWidth: 0 }}>
              <Typography variant="h6">{t('account.loggedAs', { name: session.name })}</Typography>
              <Typography color="text.secondary" noWrap>
                {session.email ?? session.phone}
              </Typography>
            </Box>
            <Button variant="outlined" onClick={logout}>
              {t('account.logout')}
            </Button>
          </Stack>

          <Box>
            <Typography variant="h6" component="h2" gutterBottom>
              {t('account.orders')}
            </Typography>
            {orders === null && !error ? (
              <Box sx={{ display: 'grid', placeItems: 'center', py: 4 }}>
                <CircularProgress />
              </Box>
            ) : orders && orders.length === 0 ? (
              <EmptyState title={t('account.noOrders')} />
            ) : (
              <Stack spacing={1.5}>
                {orders?.map((o) => (
                  <Card key={o.id} variant="outlined">
                    <CardContent sx={{ display: 'flex', alignItems: 'center', gap: 2, '&:last-child': { pb: 2 } }}>
                      <Box sx={{ flex: 1 }}>
                        <Typography fontWeight={700}>{t('account.orderNumber', { number: o.number })}</Typography>
                        <Typography variant="body2" color="text.secondary">
                          {new Date(o.createdAt).toLocaleDateString('pt-BR', { day: '2-digit', month: '2-digit', year: 'numeric' })}
                        </Typography>
                      </Box>
                      <Stack alignItems="flex-end" spacing={0.5}>
                        <Typography fontWeight={700}>{formatMoney(o.total)}</Typography>
                        <Chip size="small" color={o.status === 'Canceled' ? 'default' : 'primary'} variant="outlined" label={statusLabel(o.status)} />
                      </Stack>
                    </CardContent>
                  </Card>
                ))}
              </Stack>
            )}
          </Box>
        </Stack>
      )}
    </Container>
  );
}
