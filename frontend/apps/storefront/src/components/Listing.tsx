'use client';

import Button from '@mui/material/Button';
import Container from '@mui/material/Container';
import Stack from '@mui/material/Stack';
import Typography from '@mui/material/Typography';
import type { PublicProductCardDto } from '@orbe/api-client';
import NextLink from 'next/link';
import { t } from '@/lib/i18n';
import { toSearch, type ListingFilters as Filters } from '@/lib/filters';
import type { PublicFacetsDto } from '@orbe/api-client';
import Box from '@mui/material/Box';
import { FiltersSidebar, ListingFilters } from './ListingFilters';
import { ProductGrid } from './ProductGrid';

interface Props {
  title: string;
  products: PublicProductCardDto[];
  page: number;
  pageSize: number;
  total: number;
  /** Monta o link de outra página mantendo os filtros. */
  basePath: string;
  query?: Record<string, string>;
  /** Filtros e ordenação (F4-FE-02); sem eles a lista é simples. */
  filters?: Filters;
  facets?: PublicFacetsDto;
}

/** Lista de produtos de categoria ou busca, com paginação por links (indexável). */
export function Listing({ title, products, page, pageSize, total, basePath, query = {}, filters, facets }: Props) {
  const pages = Math.max(1, Math.ceil(total / pageSize));
  const href = (p: number) => {
    const sp = new URLSearchParams(filters ? toSearch(query, filters) : new URLSearchParams(query).toString());
    if (p > 1) sp.set('page', String(p));
    return `${basePath}?${sp.toString()}`;
  };
  const filterProps = filters ? { filters, facets, base: query, basePath, total } : undefined;
  return (
    <Container maxWidth="lg" sx={{ py: { xs: 2, md: 4 } }}>
      <Typography variant="h5" component="h1" fontWeight={700} sx={{ mb: 2 }}>
        {title}
      </Typography>
      <Box sx={{ display: 'flex', gap: 4, alignItems: 'flex-start' }}>
        {filterProps && <FiltersSidebar {...filterProps} />}
        <Box sx={{ flex: 1, minWidth: 0 }}>
          {filterProps && <ListingFilters {...filterProps} />}
          <ProductGrid products={products} />
        </Box>
      </Box>
      {pages > 1 && (
        <Stack direction="row" spacing={2} alignItems="center" justifyContent="center" sx={{ mt: 4 }}>
          <Button component={NextLink} href={href(page - 1)} disabled={page <= 1} variant="outlined">
            {t('store.previous')}
          </Button>
          <Typography variant="body2">{t('store.page', { page, total: pages })}</Typography>
          <Button component={NextLink} href={href(page + 1)} disabled={page >= pages} variant="outlined">
            {t('store.next')}
          </Button>
        </Stack>
      )}
    </Container>
  );
}
