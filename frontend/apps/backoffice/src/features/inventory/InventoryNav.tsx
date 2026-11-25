'use client';

import Tab from '@mui/material/Tab';
import Tabs from '@mui/material/Tabs';
import Link from 'next/link';

const TABS = [
  { key: 'saldos', label: 'Saldos', href: '/estoque' },
  { key: 'entradas', label: 'Entradas', href: '/estoque/entradas' },
  { key: 'inventarios', label: 'Inventário', href: '/estoque/inventarios' },
] as const;

/** Navegação entre as áreas do estoque (abas roláveis no celular). */
export function InventoryNav({ current }: { current: (typeof TABS)[number]['key'] }) {
  return (
    <Tabs value={current} variant="scrollable" allowScrollButtonsMobile sx={{ mb: 2, borderBottom: 1, borderColor: 'divider' }}>
      {TABS.map((t) => <Tab key={t.key} value={t.key} label={t.label} component={Link} href={t.href} />)}
    </Tabs>
  );
}
