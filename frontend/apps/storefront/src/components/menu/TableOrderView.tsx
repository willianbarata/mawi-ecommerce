'use client';

import DeleteOutlineIcon from '@mui/icons-material/DeleteOutline';
import NotificationsActiveIcon from '@mui/icons-material/NotificationsActive';
import ReceiptLongIcon from '@mui/icons-material/ReceiptLong';
import Alert from '@mui/material/Alert';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Card from '@mui/material/Card';
import CardActionArea from '@mui/material/CardActionArea';
import Chip from '@mui/material/Chip';
import Container from '@mui/material/Container';
import IconButton from '@mui/material/IconButton';
import Paper from '@mui/material/Paper';
import Stack from '@mui/material/Stack';
import Typography from '@mui/material/Typography';
import {
  callWaiterFromTable,
  getPublicTable,
  okData,
  placePublicTableOrder,
  requestBillFromTable,
  type PublicMenuDto,
  type PublicMenuItemDto,
  type PublicTableDto,
} from '@mawi/api-client';
import { EmptyState, MenuItemPicker, SearchField, type PickedMenuItem } from '@mawi/ui';
import { formatMoney } from '@mawi/utils';
import { useCallback, useEffect, useMemo, useState } from 'react';
import '@/lib/browser';
import { t } from '@/lib/i18n';
import { normalize, startingPrice } from '@/lib/menu';

interface CartItem extends PickedMenuItem {
  clientId: string;
  name: string;
}

const POLL_MS = 10_000;

/** Mesa pelo QR (F8-FE-06): ver a conta, pedir pelo cardápio, chamar o garçom e pedir a conta. */
export function TableOrderView({ menu, token }: { menu: PublicMenuDto; token: string }) {
  const [table, setTable] = useState<PublicTableDto | null>(null);
  const [missing, setMissing] = useState(false);
  const [query, setQuery] = useState('');
  const [picking, setPicking] = useState<PublicMenuItemDto | null>(null);
  const [cart, setCart] = useState<CartItem[]>([]);
  const [sending, setSending] = useState(false);
  const [message, setMessage] = useState<{ tone: 'success' | 'error' | 'info'; text: string } | null>(null);

  const load = useCallback(async () => {
    try {
      const r = okData(await getPublicTable(token));
      if (r) setTable(r);
      else setMissing(true);
    } catch {
      setMissing(true);
    }
  }, [token]);

  useEffect(() => {
    void load();
    const id = setInterval(() => void load(), POLL_MS);
    return () => clearInterval(id);
  }, [load]);

  const categories = useMemo(() => {
    const q = normalize(query.trim());
    if (!q) return menu.categories;
    return menu.categories.map((c) => ({ ...c, items: c.items.filter((i) => normalize(i.name).includes(q)) })).filter((c) => c.items.length > 0);
  }, [menu, query]);

  const cartTotal = cart.reduce((s, i) => s + i.unitEstimate * i.quantity, 0);

  const send = async () => {
    setSending(true);
    try {
      const r = okData(await placePublicTableOrder(token, { items: cart.map((i) => ({ clientId: i.clientId, itemId: i.itemId, variantId: i.variantId, quantity: i.quantity, notes: i.notes, modifiers: i.modifiers })) }));
      if (r) setTable(r);
      setCart([]);
      setMessage({ tone: 'success', text: r?.approvalRequired ? `${t('tableOrder.sent')} ${t('tableOrder.approvalHint')}` : t('tableOrder.sent') });
    } catch {
      setMessage({ tone: 'error', text: t('tableOrder.error') });
    } finally {
      setSending(false);
    }
  };

  const action = async (kind: 'call' | 'bill') => {
    try {
      const r = okData(kind === 'call' ? await callWaiterFromTable(token) : await requestBillFromTable(token));
      if (r) setTable(r);
      setMessage({ tone: 'info', text: kind === 'call' ? t('tableOrder.waiterCalled') : t('tableOrder.billRequested') });
    } catch {
      setMessage({ tone: 'error', text: t('tableOrder.error') });
    }
  };

  if (missing) return <EmptyState title={t('tableOrder.notFound')} />;

  return (
    <Box sx={{ pb: cart.length > 0 ? 14 : 4 }}>
      <Container maxWidth="md" sx={{ pt: 2 }}>
        <Typography variant="h4" component="h1" fontWeight={700}>
          {table ? t('tableOrder.title', { number: table.number }) : t('menu.title')}
        </Typography>
        <Typography color="text.secondary" sx={{ mb: 2 }}>
          {t('tableOrder.subtitle')}
        </Typography>

        <Stack direction="row" spacing={1} sx={{ mb: 2 }}>
          <Button variant="outlined" startIcon={<NotificationsActiveIcon />} onClick={() => void action('call')}>
            {t('tableOrder.callWaiter')}
          </Button>
          <Button variant="outlined" startIcon={<ReceiptLongIcon />} disabled={!table?.hasTab || table.billRequested} onClick={() => void action('bill')}>
            {t('tableOrder.requestBill')}
          </Button>
        </Stack>
        {message && (
          <Alert severity={message.tone} sx={{ mb: 2 }} onClose={() => setMessage(null)}>
            {message.text}
          </Alert>
        )}

        {table?.hasTab && table.items.length > 0 && (
          <Paper variant="outlined" sx={{ p: 2, mb: 2 }}>
            <Typography variant="subtitle1" fontWeight={700} gutterBottom>
              {t('tableOrder.yourTab')}
            </Typography>
            {table.items.map((i, index) => (
              <Stack key={index} direction="row" alignItems="center" spacing={1} sx={{ py: 0.5 }}>
                <Box sx={{ flex: 1, minWidth: 0 }}>
                  <Typography noWrap>
                    {i.quantity} × {i.name}
                  </Typography>
                  {i.modifiers.length > 0 && (
                    <Typography variant="caption" color="text.secondary" noWrap display="block">
                      {i.modifiers.join(' · ')}
                    </Typography>
                  )}
                </Box>
                <Chip size="small" label={t(`tableOrder.status${i.status as 'Sent'}`)} color={i.status === 'Sent' ? 'success' : 'default'} />
                <Typography>{formatMoney(i.total)}</Typography>
              </Stack>
            ))}
            <Stack direction="row" justifyContent="space-between" sx={{ mt: 1 }}>
              <Typography fontWeight={700}>{t('tableOrder.total')}</Typography>
              <Typography fontWeight={800}>{formatMoney(table.total)}</Typography>
            </Stack>
          </Paper>
        )}

        <SearchField value={query} onChange={setQuery} placeholder={t('menu.search')} />
        <Stack spacing={3} sx={{ mt: 2 }}>
          {categories.map((c) => (
            <Box key={c.id}>
              <Typography variant="h6" fontWeight={700} gutterBottom>
                {c.name}
              </Typography>
              <Stack spacing={1}>
                {c.items.map((item) => {
                  const price = startingPrice(item);
                  return (
                    <Card key={item.id} variant="outlined">
                      <CardActionArea disabled={!item.available} onClick={() => setPicking(item)} sx={{ p: 1.5, display: 'flex', gap: 1.5, justifyContent: 'flex-start' }}>
                        {item.thumb && <Box component="img" src={item.thumb} alt="" sx={{ width: 64, height: 64, objectFit: 'cover', borderRadius: 1, flexShrink: 0 }} />}
                        <Box sx={{ flex: 1, minWidth: 0 }}>
                          <Typography fontWeight={600}>{item.name}</Typography>
                          {item.description && (
                            <Typography variant="body2" color="text.secondary" noWrap>
                              {item.description}
                            </Typography>
                          )}
                        </Box>
                        <Typography fontWeight={700}>{price.fromLabel ? t('menu.from', { price: formatMoney(price.price) }) : formatMoney(price.price)}</Typography>
                      </CardActionArea>
                    </Card>
                  );
                })}
              </Stack>
            </Box>
          ))}
        </Stack>
      </Container>

      {picking && (
        <MenuItemPicker
          item={picking}
          addLabel={(price) => t('tableOrder.add', { price })}
          onClose={() => setPicking(null)}
          onAdd={(p) => {
            setCart((c) => [...c, { ...p, clientId: crypto.randomUUID(), name: picking.name }]);
            setPicking(null);
          }}
        />
      )}

      {cart.length > 0 && (
        <Paper elevation={8} sx={{ position: 'fixed', left: 0, right: 0, bottom: 0, p: 1.5, borderRadius: 0 }}>
          <Container maxWidth="md">
            <Typography variant="subtitle2">{t('tableOrder.cart', { count: cart.length })}</Typography>
            <Stack sx={{ maxHeight: 120, overflow: 'auto', mb: 1 }}>
              {cart.map((i) => (
                <Stack key={i.clientId} direction="row" alignItems="center">
                  <Typography variant="body2" sx={{ flex: 1 }} noWrap>
                    {i.quantity} × {i.name}
                    {i.description ? ` · ${i.description}` : ''}
                  </Typography>
                  <IconButton size="small" aria-label={t('tableOrder.remove')} onClick={() => setCart((c) => c.filter((x) => x.clientId !== i.clientId))}>
                    <DeleteOutlineIcon fontSize="small" />
                  </IconButton>
                </Stack>
              ))}
            </Stack>
            <Button variant="contained" size="large" fullWidth disabled={sending} onClick={() => void send()}>
              {t('tableOrder.send', { price: formatMoney(cartTotal) })}
            </Button>
          </Container>
        </Paper>
      )}
    </Box>
  );
}
