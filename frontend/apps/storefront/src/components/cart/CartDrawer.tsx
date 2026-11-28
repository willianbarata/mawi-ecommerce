'use client';

import AddIcon from '@mui/icons-material/Add';
import CloseIcon from '@mui/icons-material/Close';
import DeleteOutlineIcon from '@mui/icons-material/DeleteOutline';
import RemoveIcon from '@mui/icons-material/Remove';
import Alert from '@mui/material/Alert';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Divider from '@mui/material/Divider';
import Drawer from '@mui/material/Drawer';
import IconButton from '@mui/material/IconButton';
import Stack from '@mui/material/Stack';
import Typography from '@mui/material/Typography';
import { EmptyState } from '@orbe/ui';
import { formatMoney } from '@orbe/utils';
import NextLink from 'next/link';
import { t } from '@/lib/i18n';
import { useCart } from './CartProvider';

/** Carrinho em gaveta (F4-FE-04): à direita no desktop, tela cheia no celular. */
export function CartDrawer() {
  const { cart, open, setOpen, setQuantity, remove, busy, error } = useCart();
  const items = cart?.items ?? [];

  return (
    <Drawer anchor="right" open={open} onClose={() => setOpen(false)} slotProps={{ paper: { sx: { width: { xs: '100%', sm: 420 } } } }}>
      <Stack sx={{ height: '100%' }}>
        <Stack direction="row" alignItems="center" justifyContent="space-between" sx={{ px: 2, py: 1.5 }}>
          <Typography variant="h6" component="h2">
            {t('cart.title')}
          </Typography>
          <IconButton aria-label={t('common.close')} onClick={() => setOpen(false)}>
            <CloseIcon />
          </IconButton>
        </Stack>
        <Divider />

        <Box sx={{ flex: 1, overflowY: 'auto', px: 2 }}>
          {error && (
            <Alert severity="error" sx={{ mt: 2 }}>
              {t('cart.unavailable')}
            </Alert>
          )}
          {items.length === 0 ? (
            <EmptyState title={t('cart.empty')} description={t('cart.emptyHint')} />
          ) : (
            items.map((item) => (
              <Stack key={item.id} direction="row" spacing={1.5} sx={{ py: 2, borderBottom: 1, borderColor: 'divider' }}>
                <Box sx={{ flex: 1, minWidth: 0 }}>
                  <Typography fontWeight={600}>{item.name}</Typography>
                  {item.variantName && (
                    <Typography variant="body2" color="text.secondary">
                      {item.variantName}
                    </Typography>
                  )}
                  {item.options && (
                    <Typography variant="body2" color="text.secondary">
                      {item.options}
                    </Typography>
                  )}
                  <Typography variant="body2" color="text.secondary">
                    {formatMoney(item.unitPrice)}
                  </Typography>
                  <Stack direction="row" alignItems="center" sx={{ mt: 1 }}>
                    <IconButton size="small" aria-label="-" disabled={busy || item.quantity <= 1} onClick={() => setQuantity(item, item.quantity - 1)}>
                      <RemoveIcon fontSize="small" />
                    </IconButton>
                    <Typography sx={{ minWidth: 28, textAlign: 'center' }}>{item.quantity}</Typography>
                    <IconButton size="small" aria-label="+" disabled={busy} onClick={() => setQuantity(item, item.quantity + 1)}>
                      <AddIcon fontSize="small" />
                    </IconButton>
                    <IconButton size="small" aria-label={t('cart.remove')} disabled={busy} onClick={() => remove(item)} sx={{ ml: 'auto' }}>
                      <DeleteOutlineIcon fontSize="small" />
                    </IconButton>
                  </Stack>
                </Box>
                <Typography fontWeight={700}>{formatMoney(item.total)}</Typography>
              </Stack>
            ))
          )}
        </Box>

        {items.length > 0 && (
          <Box sx={{ p: 2, borderTop: 1, borderColor: 'divider', pb: 'calc(16px + env(safe-area-inset-bottom))' }}>
            <Stack direction="row" justifyContent="space-between" sx={{ mb: 1.5 }}>
              <Typography>{t('cart.subtotal')}</Typography>
              <Typography fontWeight={700}>{formatMoney(cart?.subtotal ?? 0)}</Typography>
            </Stack>
            <Button component={NextLink} href="/checkout" variant="contained" size="large" fullWidth onClick={() => setOpen(false)} sx={{ py: 1.5 }}>
              {t('cart.checkout')}
            </Button>
            <Button fullWidth onClick={() => setOpen(false)} sx={{ mt: 1 }}>
              {t('cart.continue')}
            </Button>
          </Box>
        )}
      </Stack>
    </Drawer>
  );
}
