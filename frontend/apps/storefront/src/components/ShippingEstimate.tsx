'use client';

import LocalShippingOutlinedIcon from '@mui/icons-material/LocalShippingOutlined';
import Alert from '@mui/material/Alert';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Stack from '@mui/material/Stack';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import { okData, publicShippingQuote, type ShippingQuoteDto } from '@orbe/api-client';
import { formatMoney } from '@orbe/utils';
import { useState } from 'react';
import { t } from '@/lib/i18n';
import { useCart } from './cart/CartProvider';

const onlyDigits = (v: string) => v.replace(/\D/g, '');
const maskCep = (v: string) => onlyDigits(v).slice(0, 8).replace(/^(\d{5})(\d)/, '$1-$2');

/**
 * Frete por CEP na página do produto (F4-FE-03): só uma estimativa para o valor do item;
 * o frete cobrado é recalculado no checkout com o carrinho inteiro.
 */
export function ShippingEstimate({ amount }: { amount: number }) {
  const { storefrontId } = useCart();
  const [cep, setCep] = useState('');
  const [options, setOptions] = useState<ShippingQuoteDto[] | null>(null);
  const [busy, setBusy] = useState(false);
  const [failed, setFailed] = useState(false);

  async function quote() {
    setBusy(true);
    setFailed(false);
    try {
      setOptions(okData(await publicShippingQuote({ storefrontId, postalCode: onlyDigits(cep), cartSubtotal: amount })) ?? []);
    } catch {
      setFailed(true);
      setOptions(null);
    } finally {
      setBusy(false);
    }
  }

  return (
    <Box sx={{ border: 1, borderColor: 'divider', borderRadius: 2, p: 1.5 }}>
      <Stack direction="row" spacing={1} alignItems="center" sx={{ mb: 1 }}>
        <LocalShippingOutlinedIcon fontSize="small" color="action" />
        <Typography variant="subtitle2">{t('store.shippingEstimate')}</Typography>
      </Stack>
      <Stack direction="row" spacing={1} component="form" onSubmit={(e) => (e.preventDefault(), void quote())}>
        <TextField
          size="small"
          label={t('checkout.postalCode')}
          value={cep}
          onChange={(e) => setCep(maskCep(e.target.value))}
          autoComplete="postal-code"
          inputProps={{ inputMode: 'numeric' }}
          sx={{ maxWidth: 160 }}
        />
        <Button type="submit" variant="outlined" disabled={busy || onlyDigits(cep).length !== 8}>
          {t('store.calculate')}
        </Button>
      </Stack>
      {failed && (
        <Alert severity="error" sx={{ mt: 1 }}>
          {t('cart.unavailable')}
        </Alert>
      )}
      {options && options.length === 0 && (
        <Typography variant="body2" color="text.secondary" sx={{ mt: 1 }}>
          {t('checkout.noShipping')}
        </Typography>
      )}
      {options && options.length > 0 && (
        <Stack spacing={0.5} sx={{ mt: 1 }} role="status">
          {options.map((o) => (
            <Stack key={o.ruleId} direction="row" spacing={1}>
              <Typography variant="body2" sx={{ flex: 1 }}>
                {o.name} · {o.estimatedDays === 0 ? t('checkout.today') : t('checkout.days', { days: o.estimatedDays })}
              </Typography>
              <Typography variant="body2" fontWeight={700} color={o.isFree || o.price === 0 ? 'success.main' : 'text.primary'}>
                {o.isFree || o.price === 0 ? t('checkout.free') : formatMoney(o.price)}
              </Typography>
            </Stack>
          ))}
          <Typography variant="caption" color="text.secondary">
            {t('store.shippingEstimateHint')}
          </Typography>
        </Stack>
      )}
    </Box>
  );
}
