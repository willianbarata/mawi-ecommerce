'use client';

import Box from '@mui/material/Box';
import Card from '@mui/material/Card';
import CardActionArea from '@mui/material/CardActionArea';
import CardContent from '@mui/material/CardContent';
import Chip from '@mui/material/Chip';
import Stack from '@mui/material/Stack';
import Typography from '@mui/material/Typography';
import type { PublicProductCardDto } from '@orbe/api-client';
import { EmptyState } from '@orbe/ui';
import { formatMoney } from '@orbe/utils';
import NextLink from 'next/link';
import { t } from '@/lib/i18n';

export function ProductGrid({ products }: { products: PublicProductCardDto[] }) {
  if (products.length === 0) return <EmptyState title={t('store.noProducts')} description={t('store.noProductsHint')} />;
  return (
    <Box sx={{ display: 'grid', gap: { xs: 1.5, md: 2.5 }, gridTemplateColumns: { xs: 'repeat(2, 1fr)', sm: 'repeat(3, 1fr)', md: 'repeat(4, 1fr)' } }}>
      {products.map((p) => (
        <ProductCard key={p.id} product={p} />
      ))}
    </Box>
  );
}

export function ProductCard({ product }: { product: PublicProductCardDto }) {
  const image = product.medium ?? product.thumb;
  const off = product.compareAtPrice ? Math.round((1 - product.price / product.compareAtPrice) * 100) : 0;
  return (
    <Card variant="outlined" sx={{ height: '100%', opacity: product.available ? 1 : 0.6 }}>
      <CardActionArea component={NextLink} href={`/p/${product.slug}`} sx={{ height: '100%', display: 'flex', flexDirection: 'column', alignItems: 'stretch' }}>
        <Box sx={{ position: 'relative', aspectRatio: '1', bgcolor: 'action.hover', display: 'grid', placeItems: 'center', overflow: 'hidden' }}>
          {image ? (
            <Box component="img" src={image} alt={product.name} loading="lazy" sx={{ width: '100%', height: '100%', objectFit: 'cover' }} />
          ) : (
            <Typography variant="h3" color="text.disabled" aria-hidden>
              {product.name.slice(0, 1)}
            </Typography>
          )}
          <Stack direction="row" spacing={0.5} sx={{ position: 'absolute', top: 8, left: 8 }}>
            {off > 0 && <Chip size="small" color="secondary" label={`-${off}%`} />}
            {!product.available && <Chip size="small" label={t('store.unavailable')} />}
          </Stack>
        </Box>
        <CardContent sx={{ flex: 1, display: 'flex', flexDirection: 'column', gap: 0.5 }}>
          <Typography variant="body2" sx={{ display: '-webkit-box', WebkitLineClamp: 2, WebkitBoxOrient: 'vertical', overflow: 'hidden', minHeight: '2.8em' }}>
            {product.name}
          </Typography>
          <Box sx={{ mt: 'auto' }}>
            {product.compareAtPrice && (
              <Typography variant="caption" color="text.secondary" sx={{ textDecoration: 'line-through' }}>
                {formatMoney(product.compareAtPrice)}
              </Typography>
            )}
            <Typography variant="subtitle1" fontWeight={700} color="primary">
              {product.hasVariants && (
                <Typography component="span" variant="caption" color="text.secondary" sx={{ mr: 0.5 }}>
                  {t('store.fromPrice')}
                </Typography>
              )}
              {formatMoney(product.price)}
            </Typography>
          </Box>
        </CardContent>
      </CardActionArea>
    </Card>
  );
}
