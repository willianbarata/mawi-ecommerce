'use client';

import Badge from '@mui/material/Badge';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Chip from '@mui/material/Chip';
import Drawer from '@mui/material/Drawer';
import FormControlLabel from '@mui/material/FormControlLabel';
import MenuItem from '@mui/material/MenuItem';
import Stack from '@mui/material/Stack';
import Switch from '@mui/material/Switch';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import TuneIcon from '@mui/icons-material/Tune';
import type { PublicFacetsDto } from '@mawi/api-client';
import { useRouter } from 'next/navigation';
import { useEffect, useState, useTransition } from 'react';
import { activeCount, SORTS, toggleAttr, toSearch, type ListingFilters as Filters, type Sort } from '@/lib/filters';
import { t } from '@/lib/i18n';

interface Props {
  facets?: PublicFacetsDto;
  filters: Filters;
  /** Parâmetros que ficam fixos na URL (ex.: a busca "q"). */
  base: Record<string, string>;
  basePath: string;
  total: number;
}

/**
 * Filtros e ordenação da categoria/busca (F4-FE-02): no desktop ficam na lateral; no celular,
 * o botão "Filtrar" abre uma gaveta de baixo (bottom sheet). Cada mudança vira URL (indexável e compartilhável).
 */
export function ListingFilters(props: Props) {
  const { filters, basePath, base } = props;
  const router = useRouter();
  const [open, setOpen] = useState(false);
  const [pending, start] = useTransition();
  const apply = (next: Filters) => start(() => router.push(`${basePath}?${toSearch(base, next)}`, { scroll: false }));
  const count = activeCount(filters);

  return (
    <>
      <Stack direction="row" spacing={1} alignItems="center" sx={{ mb: 2 }}>
        <Badge badgeContent={count} color="primary" sx={{ display: { md: 'none' } }}>
          <Button variant="outlined" startIcon={<TuneIcon />} onClick={() => setOpen(true)}>
            {t('store.filters')}
          </Button>
        </Badge>
        <Typography variant="body2" color="text.secondary" sx={{ flex: 1 }}>
          {props.total === 1 ? t('store.resultsOne') : t('store.resultsCount', { count: props.total })}
        </Typography>
        <TextField
          select
          size="small"
          label={t('store.sortBy')}
          value={filters.sort}
          onChange={(e) => apply({ ...filters, sort: e.target.value as Sort })}
          sx={{ minWidth: 170 }}
        >
          {SORTS.map((s) => (
            <MenuItem key={s} value={s}>
              {t(`store.sort_${s}`)}
            </MenuItem>
          ))}
        </TextField>
      </Stack>
      <Drawer anchor="bottom" open={open} onClose={() => setOpen(false)} slotProps={{ paper: { sx: { borderTopLeftRadius: 16, borderTopRightRadius: 16, maxHeight: '85vh' } } }}>
        <Box sx={{ p: 2 }}>
          <Typography variant="h6" sx={{ mb: 1 }}>
            {t('store.filtersTitle')}
          </Typography>
          <FilterFields {...props} apply={apply} />
          <Button fullWidth variant="contained" size="large" sx={{ mt: 2 }} disabled={pending} onClick={() => setOpen(false)}>
            {props.total === 1 ? t('store.applyOne') : t('store.applyFilters', { count: props.total })}
          </Button>
        </Box>
      </Drawer>
    </>
  );
}

/** Lateral do desktop (fica oculta no celular, onde a gaveta faz o mesmo papel). */
export function FiltersSidebar(props: Props) {
  const router = useRouter();
  const [, start] = useTransition();
  const apply = (next: Filters) => start(() => router.push(`${props.basePath}?${toSearch(props.base, next)}`, { scroll: false }));
  return (
    <Box component="aside" aria-label={t('store.filtersTitle')} sx={{ display: { xs: 'none', md: 'block' }, width: 240, flexShrink: 0 }}>
      <FilterFields {...props} apply={apply} />
    </Box>
  );
}

function FilterFields({ facets, filters, apply }: Props & { apply: (f: Filters) => void }) {
  const [min, setMin] = useState(filters.minPrice?.toString() ?? '');
  const [max, setMax] = useState(filters.maxPrice?.toString() ?? '');
  useEffect(() => {
    setMin(filters.minPrice?.toString() ?? '');
    setMax(filters.maxPrice?.toString() ?? '');
  }, [filters.minPrice, filters.maxPrice]);

  const commitPrice = () => {
    const parse = (v: string) => {
      const n = Number(v.replace(',', '.'));
      return Number.isFinite(n) && n > 0 ? n : undefined;
    };
    const next = { ...filters, minPrice: parse(min), maxPrice: parse(max) };
    if (next.minPrice !== filters.minPrice || next.maxPrice !== filters.maxPrice) apply(next);
  };

  return (
    <Stack spacing={2.5}>
      <Box>
        <Typography variant="subtitle2" sx={{ mb: 1 }}>
          {t('store.priceRange')}
        </Typography>
        <Stack direction="row" spacing={1} component="form" onSubmit={(e) => { e.preventDefault(); commitPrice(); }}>
          <TextField size="small" label={t('store.priceMin')} value={min} onChange={(e) => setMin(e.target.value)} onBlur={commitPrice} placeholder={facets ? String(Math.floor(facets.minPrice)) : ''} slotProps={{ htmlInput: { inputMode: 'decimal' } }} />
          <TextField size="small" label={t('store.priceMax')} value={max} onChange={(e) => setMax(e.target.value)} onBlur={commitPrice} placeholder={facets ? String(Math.ceil(facets.maxPrice)) : ''} slotProps={{ htmlInput: { inputMode: 'decimal' } }} />
          <button type="submit" hidden />
        </Stack>
      </Box>
      <FormControlLabel
        control={<Switch checked={filters.inStock} onChange={(e) => apply({ ...filters, inStock: e.target.checked })} />}
        label={facets ? `${t('store.onlyAvailable')} (${facets.available})` : t('store.onlyAvailable')}
      />
      {facets?.attributes.map((facet) => (
        <Box key={facet.key}>
          <Typography variant="subtitle2" sx={{ mb: 1 }}>
            {facet.key}
          </Typography>
          <Stack direction="row" flexWrap="wrap" useFlexGap spacing={1}>
            {facet.values.map((v) => {
              const on = filters.attr.includes(`${facet.key}:${v.value}`);
              return (
                <Chip
                  key={v.value}
                  label={`${v.value} (${v.count})`}
                  color={on ? 'primary' : 'default'}
                  variant={on ? 'filled' : 'outlined'}
                  aria-pressed={on}
                  onClick={() => apply(toggleAttr(filters, facet.key, v.value))}
                />
              );
            })}
          </Stack>
        </Box>
      ))}
      {activeCount(filters) > 0 && (
        <Button variant="text" onClick={() => apply({ ...filters, minPrice: undefined, maxPrice: undefined, inStock: false, attr: [] })}>
          {t('store.clearFilters')}
        </Button>
      )}
    </Stack>
  );
}
