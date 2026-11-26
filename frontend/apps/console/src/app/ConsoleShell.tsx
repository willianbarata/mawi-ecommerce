'use client';

import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Chip from '@mui/material/Chip';
import Stack from '@mui/material/Stack';
import Typography from '@mui/material/Typography';
import AccountTreeOutlinedIcon from '@mui/icons-material/AccountTreeOutlined';
import ApartmentOutlinedIcon from '@mui/icons-material/ApartmentOutlined';
import DashboardOutlinedIcon from '@mui/icons-material/DashboardOutlined';
import LogoutIcon from '@mui/icons-material/Logout';
import ShieldOutlinedIcon from '@mui/icons-material/ShieldOutlined';
import WorkspacePremiumOutlinedIcon from '@mui/icons-material/WorkspacePremiumOutlined';
import { AppShell, OfflineBanner, type NavItem } from '@orbe/ui';
import { usePathname, useRouter } from 'next/navigation';
import type { ReactNode } from 'react';
import { setStoredConsoleToken } from './ConsoleProviders';

const NAV_ITEMS: NavItem[] = [
  { key: 'visao-geral', label: 'Visão geral', href: '/', icon: <DashboardOutlinedIcon />, primary: true, group: 'Operação' },
  { key: 'tenants', label: 'Tenants', href: '/tenants', icon: <ApartmentOutlinedIcon />, primary: true, group: 'Operação' },
  { key: 'planos', label: 'Planos', href: '/planos', icon: <WorkspacePremiumOutlinedIcon />, primary: true, group: 'Catálogo SaaS' },
  { key: 'perfis', label: 'Perfis e segmentos', href: '/perfis', icon: <AccountTreeOutlinedIcon />, primary: true, group: 'Catálogo SaaS' },
];

export function ConsoleShell({ onLogout, hasToken, children }: { onLogout?: () => void; hasToken?: boolean; children: ReactNode }) {
  const router = useRouter();
  const pathname = usePathname();

  const active =
    [...NAV_ITEMS]
      .sort((a, b) => b.href.length - a.href.length)
      .find((item) => (item.href === '/' ? pathname === '/' : pathname.startsWith(item.href)))?.key ?? 'visao-geral';

  const handleLogout = async () => {
    setStoredConsoleToken(null);
    await fetch('/api/auth/session', { method: 'DELETE' }).catch(() => undefined);
    onLogout?.();
  };

  const brand = (
    <Stack direction="row" spacing={1} sx={{ alignItems: 'center', minWidth: 0 }}>
      <ShieldOutlinedIcon color="primary" />
      <Typography variant="h6" noWrap>
        Orbe Console
      </Typography>
      <Chip size="small" label="Super Admin" color="primary" variant="outlined" />
    </Stack>
  );

  return (
    <AppShell
      brand={brand}
      items={NAV_ITEMS}
      activeKey={active}
      onNavigate={(item) => router.push(item.href)}
      headerActions={
        hasToken ? (
          <Button size="small" color="inherit" startIcon={<LogoutIcon />} onClick={handleLogout}>
            Encerrar sessão
          </Button>
        ) : undefined
      }
    >
      <OfflineBanner />
      <Box>{children}</Box>
    </AppShell>
  );
}
