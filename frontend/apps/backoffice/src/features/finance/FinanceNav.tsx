'use client';

import Tab from '@mui/material/Tab';
import Tabs from '@mui/material/Tabs';
import Link from 'next/link';

const TABS = [
  { key: 'visao-geral', label: 'Visão Geral', href: '/financeiro' },
  { key: 'contas', label: 'Contas & Extrato', href: '/financeiro/contas' },
  { key: 'a-receber', label: 'A Receber', href: '/financeiro/a-receber' },
  { key: 'a-pagar', label: 'A Pagar', href: '/financeiro/a-pagar' },
] as const;

export function FinanceNav({ current }: { current: (typeof TABS)[number]['key'] }) {
  return (
    <Tabs value={current} variant="scrollable" allowScrollButtonsMobile sx={{ mb: 2, borderBottom: 1, borderColor: 'divider' }}>
      {TABS.map((t) => (
        <Tab key={t.key} value={t.key} label={t.label} component={Link} href={t.href} />
      ))}
    </Tabs>
  );
}
