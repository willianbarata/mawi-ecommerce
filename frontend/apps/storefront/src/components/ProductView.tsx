'use client';

import AddIcon from '@mui/icons-material/Add';
import AddShoppingCartIcon from '@mui/icons-material/AddShoppingCart';
import RemoveIcon from '@mui/icons-material/Remove';
import WhatsAppIcon from '@mui/icons-material/WhatsApp';
import Box from '@mui/material/Box';
import Breadcrumbs from '@mui/material/Breadcrumbs';
import Button from '@mui/material/Button';
import Chip from '@mui/material/Chip';
import Container from '@mui/material/Container';
import IconButton from '@mui/material/IconButton';
import Link from '@mui/material/Link';
import Stack from '@mui/material/Stack';
import ToggleButton from '@mui/material/ToggleButton';
import ToggleButtonGroup from '@mui/material/ToggleButtonGroup';
import Typography from '@mui/material/Typography';
import type { PublicCategoryDto, PublicProductDto } from '@orbe/api-client';
import { formatMoney } from '@orbe/utils';
import NextLink from 'next/link';
import { useEffect, useMemo, useState } from 'react';
import { track } from '@/lib/analytics';
import { t } from '@/lib/i18n';
import { whatsappLink } from '@/lib/theme';
import { estimateExtra, pendingGroups, toChoices, type ModifierSelection } from '@/lib/modifiers';
import { useCart } from './cart/CartProvider';
import { ModifierGroups } from './ModifierGroups';
import { ShippingEstimate } from './ShippingEstimate';

interface Props {
  product: PublicProductDto;
  category?: PublicCategoryDto;
  whatsAppNumber?: string | null;
}

/** Página do produto (F4-FE-03): galeria, grade de variações com disponibilidade, preço e compra. */
export function ProductView({ product, category, whatsAppNumber }: Props) {
  const attributes = Object.entries(product.options);
  const [selected, setSelected] = useState<Record<string, string>>(() => {
    // Pré-seleciona, atributo a atributo e na ordem das opções, o primeiro valor com variação disponível.
    const pick: Record<string, string> = {};
    for (const [name, values] of Object.entries(product.options)) {
      const fits = (value: string, onlyAvailable: boolean) =>
        product.variants.some((v) => (!onlyAvailable || v.available) && v.attributes[name] === value && Object.entries(pick).every(([k, val]) => v.attributes[k] === val));
      const value = values.find((x) => fits(x, true)) ?? values.find((x) => fits(x, false));
      if (value) pick[name] = value;
    }
    return pick;
  });
  const [image, setImage] = useState(0);
  const [quantity, setQuantity] = useState(1);
  const [modifiers, setModifiers] = useState<ModifierSelection>({});
  const cart = useCart();

  const variant = useMemo(
    () => (attributes.length === 0 ? undefined : product.variants.find((v) => attributes.every(([name]) => v.attributes[name] === selected[name]))),
    [attributes, product.variants, selected],
  );
  const groups = product.modifierGroups;
  const pending = pendingGroups(groups, modifiers);
  // Estimativa para exibir; o valor cobrado sai do servidor (carrinho e checkout recalculam).
  const price = (variant?.price ?? product.price) + estimateExtra(groups, modifiers);
  const available = attributes.length === 0 ? product.available : (variant?.available ?? false);
  const gallery = product.gallery;
  const current = gallery[image];

  /** Um valor fica desabilitado quando nenhuma variação disponível combina com o restante da seleção. */
  const valueAvailable = (name: string, value: string) =>
    product.variants.some((v) => v.available && v.attributes[name] === value && attributes.every(([other]) => other === name || !selected[other] || v.attributes[other] === selected[other]));

  // F4-FE-07: visualização do produto (só com consentimento; ver lib/analytics).
  useEffect(() => {
    track({ type: 'view_item', item: { id: product.id, name: product.name, price: product.price, quantity: 1 } });
  }, [product.id, product.name, product.price]);

  const label = [product.name, variant?.label].filter(Boolean).join(' — ');
  const message = t('store.whatsappMessage', { product: `${quantity}x ${label} (${formatMoney(price * quantity)})` });

  return (
    <Container maxWidth="lg" sx={{ py: { xs: 2, md: 4 } }}>
      <Breadcrumbs sx={{ mb: 2 }}>
        <Link component={NextLink} href="/" color="inherit">
          {t('store.home')}
        </Link>
        {category && (
          <Link component={NextLink} href={`/c/${category.slug}`} color="inherit">
            {category.name}
          </Link>
        )}
        <Typography color="text.primary" noWrap>
          {product.name}
        </Typography>
      </Breadcrumbs>

      <Box sx={{ display: 'grid', gap: { xs: 3, md: 5 }, gridTemplateColumns: { xs: '1fr', md: '1.1fr 1fr' } }}>
        <Box>
          <Box sx={{ aspectRatio: '1', bgcolor: 'action.hover', borderRadius: 2, overflow: 'hidden', display: 'grid', placeItems: 'center' }}>
            {current ? (
              <Box component="img" src={current.large ?? current.medium ?? current.thumb ?? ''} alt={product.name} sx={{ width: '100%', height: '100%', objectFit: 'cover' }} />
            ) : (
              <Typography variant="h1" color="text.disabled" aria-hidden>
                {product.name.slice(0, 1)}
              </Typography>
            )}
          </Box>
          {gallery.length > 1 && (
            <Stack direction="row" spacing={1} sx={{ mt: 1.5, overflowX: 'auto' }}>
              {gallery.map((g, i) => (
                <Box
                  key={g.ref}
                  component="button"
                  onClick={() => setImage(i)}
                  aria-label={`${i + 1}`}
                  sx={{ p: 0, border: 2, borderColor: i === image ? 'primary.main' : 'transparent', borderRadius: 1, overflow: 'hidden', cursor: 'pointer', flex: '0 0 64px', height: 64, bgcolor: 'transparent' }}
                >
                  <Box component="img" src={g.thumb ?? g.medium ?? ''} alt="" sx={{ width: '100%', height: '100%', objectFit: 'cover' }} />
                </Box>
              ))}
            </Stack>
          )}
        </Box>

        <Stack spacing={2.5}>
          <Box>
            <Typography variant="h4" component="h1" fontWeight={700}>
              {product.name}
            </Typography>
            {product.shortDescription && (
              <Typography color="text.secondary" sx={{ mt: 0.5 }}>
                {product.shortDescription}
              </Typography>
            )}
          </Box>

          <Box>
            {product.compareAtPrice && (
              <Typography color="text.secondary" sx={{ textDecoration: 'line-through' }}>
                {formatMoney(product.compareAtPrice)}
              </Typography>
            )}
            <Stack direction="row" spacing={1} alignItems="center">
              <Typography variant="h4" color="primary" fontWeight={800}>
                {formatMoney(price)}
              </Typography>
              {product.promotionName && <Chip color="secondary" size="small" label={product.promotionName} />}
            </Stack>
          </Box>

          {attributes.map(([name, values]) => (
            <Box key={name}>
              <Typography variant="subtitle2" gutterBottom>
                {name}
                {selected[name] ? `: ${selected[name]}` : ''}
              </Typography>
              <ToggleButtonGroup
                exclusive
                value={selected[name] ?? null}
                onChange={(_, value: string | null) => value && setSelected((s) => ({ ...s, [name]: value }))}
                aria-label={t('store.chooseOption', { name })}
                sx={{ flexWrap: 'wrap', gap: 1, '& .MuiToggleButton-root': { borderRadius: 1, border: 1, borderColor: 'divider', minWidth: 48 } }}
              >
                {values.map((value) => (
                  <ToggleButton key={value} value={value} sx={{ textDecoration: valueAvailable(name, value) ? 'none' : 'line-through' }}>
                    {value}
                  </ToggleButton>
                ))}
              </ToggleButtonGroup>
            </Box>
          ))}

          {groups.length > 0 && <ModifierGroups groups={groups} selection={modifiers} onChange={setModifiers} />}

          <Stack direction="row" spacing={2} alignItems="center">
            <Typography variant="subtitle2">{t('store.quantity')}</Typography>
            <Stack direction="row" alignItems="center" sx={{ border: 1, borderColor: 'divider', borderRadius: 1 }}>
              <IconButton aria-label="-" onClick={() => setQuantity((q) => Math.max(1, q - 1))}>
                <RemoveIcon />
              </IconButton>
              <Typography sx={{ minWidth: 32, textAlign: 'center' }} aria-live="polite">
                {quantity}
              </Typography>
              <IconButton aria-label="+" onClick={() => setQuantity((q) => q + 1)}>
                <AddIcon />
              </IconButton>
            </Stack>
          </Stack>

          {available ? (
            <Stack spacing={1.5}>
              <Button
                variant="contained"
                size="large"
                startIcon={<AddShoppingCartIcon />}
                disabled={cart.busy || (attributes.length > 0 && !variant) || pending.length > 0}
                onClick={async () => {
                  if (await cart.add(product.id, variant?.id ?? null, quantity, toChoices(modifiers))) {
                    track({ type: 'add_to_cart', item: { id: variant?.id ?? product.id, name: label, price, quantity } });
                    setModifiers({});
                  }
                }}
                sx={{ py: 1.5 }}
              >
                {t('store.addToCart')}
              </Button>
              {pending.length > 0 && (
                <Typography variant="body2" color="warning.main" role="status">
                  {t('store.modifierPending', { groups: pending.map((g) => g.name).join(', ') })}
                </Typography>
              )}
              {whatsAppNumber && (
                <Button variant="outlined" color="success" startIcon={<WhatsAppIcon />} href={whatsappLink(whatsAppNumber, message)} target="_blank" rel="noopener">
                  {t('store.whatsapp')}
                </Button>
              )}
            </Stack>
          ) : (
            <Button variant="outlined" size="large" disabled sx={{ py: 1.5 }}>
              {t('store.unavailable')}
            </Button>
          )}

          {available && <ShippingEstimate amount={price * quantity} />}

          {product.description && (
            <Box>
              <Typography variant="h6" component="h2" gutterBottom>
                {t('store.description')}
              </Typography>
              <Typography color="text.secondary" sx={{ whiteSpace: 'pre-line' }}>
                {product.description}
              </Typography>
            </Box>
          )}
        </Stack>
      </Box>
    </Container>
  );
}
