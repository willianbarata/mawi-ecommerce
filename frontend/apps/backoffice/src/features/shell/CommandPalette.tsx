'use client';

import Box from '@mui/material/Box';
import Chip from '@mui/material/Chip';
import Dialog from '@mui/material/Dialog';
import IconButton from '@mui/material/IconButton';
import InputAdornment from '@mui/material/InputAdornment';
import LinearProgress from '@mui/material/LinearProgress';
import List from '@mui/material/List';
import ListItemButton from '@mui/material/ListItemButton';
import ListItemIcon from '@mui/material/ListItemIcon';
import ListItemText from '@mui/material/ListItemText';
import ListSubheader from '@mui/material/ListSubheader';
import TextField from '@mui/material/TextField';
import Tooltip from '@mui/material/Tooltip';
import Typography from '@mui/material/Typography';
import AddCircleOutlineIcon from '@mui/icons-material/AddCircleOutline';
import BuildOutlinedIcon from '@mui/icons-material/BuildOutlined';
import CategoryOutlinedIcon from '@mui/icons-material/CategoryOutlined';
import EastIcon from '@mui/icons-material/East';
import PersonOutlineIcon from '@mui/icons-material/PersonOutline';
import ReceiptLongOutlinedIcon from '@mui/icons-material/ReceiptLongOutlined';
import SearchIcon from '@mui/icons-material/Search';
import { okData, searchCatalogItems, searchCustomers, searchOrders, searchServiceOrders } from '@orbe/api-client';
import type { NavItem } from '@orbe/ui';
import { formatMoney } from '@orbe/utils';
import { useQuery } from '@tanstack/react-query';
import { useTranslations } from 'next-intl';
import { useRouter } from 'next/navigation';
import { useEffect, useMemo, useRef, useState, type ReactNode } from 'react';
import { can } from '@/lib/permissions';
import { isPaletteShortcut, matchEntries, moveIndex, shouldSearch, type PaletteEntry, type PaletteKind } from './palette';

const ICONS: Record<PaletteKind, ReactNode> = {
  screen: <EastIcon fontSize="small" />,
  action: <AddCircleOutlineIcon fontSize="small" />,
  customer: <PersonOutlineIcon fontSize="small" />,
  item: <CategoryOutlinedIcon fontSize="small" />,
  order: <ReceiptLongOutlinedIcon fontSize="small" />,
  serviceOrder: <BuildOutlinedIcon fontSize="small" />,
};

/**
 * Busca universal (F1-FE-10, docs/50 §5): Ctrl+K ou o ícone abre a paleta com telas, ações
 * e resultados de clientes (nome, telefone, documento, placa, IMEI), itens, pedidos e OS.
 */
export function CommandPalette({ items, permissions }: { items: NavItem[]; permissions: string[] }) {
  const t = useTranslations('palette');
  const router = useRouter();
  const [open, setOpen] = useState(false);
  const [query, setQuery] = useState('');
  const [debounced, setDebounced] = useState('');
  const [index, setIndex] = useState(0);
  const listRef = useRef<HTMLUListElement>(null);

  useEffect(() => {
    const onKey = (e: KeyboardEvent) => {
      if (isPaletteShortcut(e)) {
        e.preventDefault();
        setOpen((v) => !v);
      }
    };
    window.addEventListener('keydown', onKey);
    return () => window.removeEventListener('keydown', onKey);
  }, []);

  useEffect(() => {
    const timer = setTimeout(() => setDebounced(query.trim()), 250);
    return () => clearTimeout(timer);
  }, [query]);

  const enabled = open && shouldSearch(debounced);
  const canCustomers = can(permissions, 'customers.customers.read');
  const canItems = can(permissions, 'catalog.items.read');
  const canOrders = can(permissions, 'sales.orders.read');
  const canOs = can(permissions, 'serviceorders.orders.read');

  const customers = useQuery({
    queryKey: ['palette', 'customers', debounced],
    enabled: enabled && canCustomers,
    queryFn: async () => okData(await searchCustomers({ q: debounced, pageSize: 5 }))?.items ?? [],
  });
  const catalog = useQuery({
    queryKey: ['palette', 'items', debounced],
    enabled: enabled && canItems,
    queryFn: async () => okData(await searchCatalogItems({ q: debounced, pageSize: 5 }))?.items ?? [],
  });
  const orders = useQuery({
    queryKey: ['palette', 'orders', debounced],
    enabled: enabled && canOrders,
    queryFn: async () => okData(await searchOrders({ q: debounced, pageSize: 5 }))?.items ?? [],
  });
  const serviceOrders = useQuery({
    queryKey: ['palette', 'serviceOrders', debounced],
    enabled: enabled && canOs,
    queryFn: async () => (okData(await searchServiceOrders({ q: debounced })) ?? []).slice(0, 5),
  });

  const sections = useMemo(() => {
    const screens: PaletteEntry[] = items.map((i) => ({ key: `s-${i.key}`, kind: 'screen', label: i.label, href: i.href }));
    const actions: PaletteEntry[] = [
      ...(can(permissions, 'sales.orders.write') ? [{ key: 'a-sale', kind: 'action' as const, label: t('newSale'), href: '/vendas/novo' }] : []),
      ...(can(permissions, 'sales.orders.write') ? [{ key: 'a-quote', kind: 'action' as const, label: t('quotes'), href: '/vendas/orcamentos' }] : []),
      ...(canOs ? [{ key: 'a-os', kind: 'action' as const, label: t('newServiceOrder'), href: '/ordens-servico' }] : []),
      ...(canItems ? [{ key: 'a-prices', kind: 'action' as const, label: t('prices'), href: '/catalogo/precos' }] : []),
    ];
    const found: Array<{ title: string; entries: PaletteEntry[] }> = [
      { title: t('actions'), entries: matchEntries(actions, query, 4) },
      { title: t('screens'), entries: matchEntries(screens, query, query ? 6 : 8) },
    ];
    if (enabled) {
      found.push(
        { title: t('customers'), entries: (customers.data ?? []).map((c) => ({ key: `c-${c.id}`, kind: 'customer', label: c.name, detail: [c.phone, c.document].filter(Boolean).join(' · '), href: `/clientes/${c.id}` })) },
        { title: t('items'), entries: (catalog.data ?? []).map((i) => ({ key: `i-${i.id}`, kind: 'item', label: i.name, detail: [i.sku, formatMoney(i.price)].filter(Boolean).join(' · '), href: `/catalogo/${i.id}` })) },
        { title: t('orders'), entries: (orders.data ?? []).map((o) => ({ key: `o-${o.id}`, kind: 'order', label: t('order', { number: o.number ?? '—' }), detail: [o.customerName, formatMoney(o.total)].filter(Boolean).join(' · '), href: `/vendas/${o.id}` })) },
        { title: t('serviceOrders'), entries: (serviceOrders.data ?? []).map((s) => ({ key: `os-${s.id}`, kind: 'serviceOrder', label: t('serviceOrder', { number: s.number }), detail: [s.customerName, s.assetLabel].filter(Boolean).join(' · '), href: `/ordens-servico/${s.id}` })) },
      );
    }
    return found.filter((s) => s.entries.length > 0);
  }, [items, permissions, query, enabled, customers.data, catalog.data, orders.data, serviceOrders.data, canItems, canOs, t]);

  const flat = sections.flatMap((s) => s.entries);
  const loading = [customers, catalog, orders, serviceOrders].some((q) => q.isFetching);

  useEffect(() => setIndex(0), [query, flat.length]);
  useEffect(() => {
    listRef.current?.querySelector<HTMLElement>(`[data-index="${index}"]`)?.scrollIntoView({ block: 'nearest' });
  }, [index]);

  const close = () => {
    setOpen(false);
    setQuery('');
  };
  const go = (entry?: PaletteEntry) => {
    if (!entry) return;
    close();
    router.push(entry.href);
  };

  let position = -1;
  return (
    <>
      <Tooltip title={t('open')}>
        <IconButton aria-label={t('open')} onClick={() => setOpen(true)}>
          <SearchIcon />
        </IconButton>
      </Tooltip>
      <Dialog open={open} onClose={close} fullWidth maxWidth="sm" sx={{ '& .MuiDialog-container': { alignItems: 'flex-start' } }} slotProps={{ paper: { sx: { mt: { xs: 1, sm: 8 }, mx: { xs: 1, sm: 4 }, width: { xs: 'calc(100% - 16px)', sm: undefined } } } }}>
        <TextField
          autoFocus
          fullWidth
          value={query}
          onChange={(e) => setQuery(e.target.value)}
          placeholder={t('placeholder')}
          onKeyDown={(e) => {
            if (e.key === 'ArrowDown' || e.key === 'ArrowUp') {
              e.preventDefault();
              setIndex((i) => moveIndex(i, e.key === 'ArrowDown' ? 1 : -1, flat.length));
            } else if (e.key === 'Enter') {
              e.preventDefault();
              go(flat[index]);
            }
          }}
          slotProps={{
            htmlInput: { 'aria-label': t('placeholder'), role: 'combobox', 'aria-expanded': true, 'aria-controls': 'palette-results' },
            input: {
              startAdornment: <InputAdornment position="start"><SearchIcon /></InputAdornment>,
              endAdornment: <InputAdornment position="end"><Chip size="small" label="Esc" variant="outlined" /></InputAdornment>,
            },
          }}
          sx={{ '& fieldset': { border: 'none' }, borderBottom: 1, borderColor: 'divider' }}
        />
        {loading ? <LinearProgress /> : <Box sx={{ height: 4 }} />}
        <List id="palette-results" ref={listRef} role="listbox" dense sx={{ maxHeight: { xs: '70vh', sm: 420 }, overflowY: 'auto', py: 0 }}>
          {sections.map((section) => (
            <li key={section.title}>
              <ul style={{ padding: 0 }}>
                <ListSubheader sx={{ lineHeight: '32px' }}>{section.title}</ListSubheader>
                {section.entries.map((entry) => {
                  position += 1;
                  const at = position;
                  return (
                    <ListItemButton key={entry.key} data-index={at} role="option" aria-selected={at === index} selected={at === index} onMouseEnter={() => setIndex(at)} onClick={() => go(entry)}>
                      <ListItemIcon sx={{ minWidth: 36 }}>{ICONS[entry.kind]}</ListItemIcon>
                      <ListItemText primary={entry.label} secondary={entry.detail || undefined} />
                    </ListItemButton>
                  );
                })}
              </ul>
            </li>
          ))}
        </List>
        {flat.length === 0 && !loading && (
          <Typography color="text.secondary" sx={{ p: 3, textAlign: 'center' }}>
            {t('empty')}
          </Typography>
        )}
        <Box sx={{ display: { xs: 'none', sm: 'flex' }, gap: 2, px: 2, py: 1, borderTop: 1, borderColor: 'divider', color: 'text.secondary' }}>
          <Typography variant="caption">{t('hintNavigate')}</Typography>
          <Typography variant="caption">{t('hintOpen')}</Typography>
          <Typography variant="caption">{t('hintShortcut')}</Typography>
        </Box>
      </Dialog>
    </>
  );
}
