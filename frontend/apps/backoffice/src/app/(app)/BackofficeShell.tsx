'use client';

import IconButton from '@mui/material/IconButton';
import Tooltip from '@mui/material/Tooltip';
import CategoryOutlinedIcon from '@mui/icons-material/CategoryOutlined';
import HomeOutlinedIcon from '@mui/icons-material/HomeOutlined';
import LogoutIcon from '@mui/icons-material/Logout';
import PeopleOutlineIcon from '@mui/icons-material/PeopleOutline';
import PointOfSaleIcon from '@mui/icons-material/PointOfSale';
import SettingsOutlinedIcon from '@mui/icons-material/SettingsOutlined';
import { AppShell, OfflineBanner, type NavItem } from '@orbe/ui';
import { useTranslations } from 'next-intl';
import { usePathname, useRouter } from 'next/navigation';
import type { ReactNode } from 'react';

/**
 * Shell do backoffice. Os itens virão de GET /me/context (módulos ativos + permissões + terminologia)
 * a partir da F1; por enquanto a lista é fixa.
 */
export function BackofficeShell({ children }: { children: ReactNode }) {
  const t = useTranslations();
  const router = useRouter();
  const pathname = usePathname();

  const items: NavItem[] = [
    { key: 'inicio', label: t('nav.home'), href: '/inicio', icon: <HomeOutlinedIcon />, primary: true },
    { key: 'vendas', label: t('nav.sales'), href: '/inicio', icon: <PointOfSaleIcon />, primary: true, group: 'Operação' },
    { key: 'itens', label: t('nav.catalog'), href: '/itens', icon: <CategoryOutlinedIcon />, primary: true, group: 'Cadastros' },
    { key: 'clientes', label: t('nav.customers'), href: '/inicio', icon: <PeopleOutlineIcon />, primary: true, group: 'Cadastros' },
    { key: 'config', label: t('nav.settings'), href: '/inicio', icon: <SettingsOutlinedIcon />, group: 'Conta' },
  ];
  const active = items.find((i) => i.href !== '/inicio' && pathname.startsWith(i.href))?.key ?? 'inicio';

  const logout = async () => {
    await fetch('/api/auth/logout', { method: 'POST' });
    router.replace('/login');
  };

  return (
    <AppShell
      brand="Minha empresa"
      items={items}
      activeKey={active}
      onNavigate={(item) => router.push(item.href)}
      headerActions={
        <Tooltip title="Sair">
          <IconButton aria-label="Sair" onClick={logout}>
            <LogoutIcon />
          </IconButton>
        </Tooltip>
      }
    >
      <OfflineBanner />
      {children}
    </AppShell>
  );
}
