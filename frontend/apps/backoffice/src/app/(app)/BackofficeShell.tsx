'use client';

import Avatar from '@mui/material/Avatar';
import Box from '@mui/material/Box';
import Divider from '@mui/material/Divider';
import IconButton from '@mui/material/IconButton';
import ListItemIcon from '@mui/material/ListItemIcon';
import ListItemText from '@mui/material/ListItemText';
import Menu from '@mui/material/Menu';
import MenuItem from '@mui/material/MenuItem';
import Typography from '@mui/material/Typography';
import CategoryOutlinedIcon from '@mui/icons-material/CategoryOutlined';
import CheckIcon from '@mui/icons-material/Check';
import GroupsOutlinedIcon from '@mui/icons-material/GroupsOutlined';
import HomeOutlinedIcon from '@mui/icons-material/HomeOutlined';
import Inventory2OutlinedIcon from '@mui/icons-material/Inventory2Outlined';
import LogoutIcon from '@mui/icons-material/Logout';
import PaymentsOutlinedIcon from '@mui/icons-material/PaymentsOutlined';
import PeopleOutlineIcon from '@mui/icons-material/PeopleOutline';
import PersonOutlineIcon from '@mui/icons-material/PersonOutline';
import CakeOutlinedIcon from '@mui/icons-material/CakeOutlined';
import BuildOutlinedIcon from '@mui/icons-material/BuildOutlined';
import HandshakeOutlinedIcon from '@mui/icons-material/HandshakeOutlined';
import EventOutlinedIcon from '@mui/icons-material/EventOutlined';
import CalculateOutlinedIcon from '@mui/icons-material/CalculateOutlined';
import SoupKitchenIcon from '@mui/icons-material/SoupKitchen';
import TableRestaurantIcon from '@mui/icons-material/TableRestaurant';
import PointOfSaleIcon from '@mui/icons-material/PointOfSale';
import SettingsOutlinedIcon from '@mui/icons-material/SettingsOutlined';
import StorefrontOutlinedIcon from '@mui/icons-material/StorefrontOutlined';
import RestaurantMenuIcon from '@mui/icons-material/RestaurantMenu';
import ReceiptLongOutlinedIcon from '@mui/icons-material/ReceiptLongOutlined';
import TwoWheelerIcon from '@mui/icons-material/TwoWheeler';
import RequestQuoteOutlinedIcon from '@mui/icons-material/RequestQuoteOutlined';
import { okData, useGetMeContext } from '@mawi/api-client';
import { AppShell, OfflineBanner, type NavItem } from '@mawi/ui';
import { useTranslations } from 'next-intl';
import { usePathname, useRouter } from 'next/navigation';
import { useState, type ReactNode } from 'react';
import { can, withActiveModules } from '@/lib/permissions';
import { CommandPalette } from '@/features/shell/CommandPalette';
import { EstablishmentSelector } from '@/features/shell/EstablishmentSelector';
import { setActiveTenant } from '@/features/shell/palette';

/**
 * Shell do backoffice: menu montado a partir de GET /me/context
 * (módulos ativos + permissões + terminologia — docs/10 §6.4), marca e troca de empresa.
 */
export function BackofficeShell({ tenantName, logoUrl, tenantId, children }: { tenantName?: string; logoUrl?: string | null; tenantId?: string; children: ReactNode }) {
  const t = useTranslations();
  const router = useRouter();
  const pathname = usePathname();
  const context = okData(useGetMeContext().data);
  // Antes de as telas buscarem dados: a unidade guardada só vale para a empresa desta sessão.
  setActiveTenant(tenantId ?? context?.tenantId);
  const [anchor, setAnchor] = useState<HTMLElement | null>(null);

  const permissions = context?.permissions ?? [];
  const items: NavItem[] = [
    { key: 'inicio', label: t('nav.home'), href: '/inicio', icon: <HomeOutlinedIcon />, primary: true },
    ...(can(permissions, 'sales.orders.read')
      ? [{ key: 'vendas', label: t('nav.sales'), href: '/vendas', icon: <PointOfSaleIcon />, primary: true, group: 'Operação' }]
      : []),
    ...(can(permissions, 'catalog.items.read')
      ? [{ key: 'catalogo', label: t('nav.catalog'), href: '/catalogo', icon: <CategoryOutlinedIcon />, primary: true, group: 'Cadastros' }]
      : []),
    ...(can(permissions, 'customers.customers.read')
      ? [{ key: 'clientes', label: t('nav.customers'), href: '/clientes', icon: <PeopleOutlineIcon />, primary: true, group: 'Cadastros' }]
      : []),
    ...(can(permissions, 'inventory.stock.read')
      ? [{ key: 'estoque', label: 'Estoque', href: '/estoque', icon: <Inventory2OutlinedIcon />, group: 'Operação' }]
      : []),
    ...(can(permissions, 'finance.accounts.read')
      ? [{ key: 'financeiro', label: t('nav.finance'), href: '/financeiro', icon: <PaymentsOutlinedIcon />, group: 'Operação' }]
      : []),
    ...(can(permissions, 'foodservice.orders.read')
      ? [{ key: 'pedidos', label: t('food.board'), href: '/pedidos', icon: <ReceiptLongOutlinedIcon />, primary: true, group: 'Operação' }]
      : []),
    ...(['foodservice.settings.manage', 'foodservice.menu.manage', 'foodservice.delivery.manage'].some((p) => can(permissions, p))
      ? [{ key: 'cardapio-digital', label: t('food.settings'), href: '/cardapio-digital', icon: <RestaurantMenuIcon />, group: 'Operação' }]
      : []),
    ...(can(permissions, 'foodservice.deliveries.own') && !can(permissions, 'foodservice.orders.read')
      ? [{ key: 'entregas', label: t('food.courierApp'), href: '/entregas', icon: <TwoWheelerIcon />, primary: true, group: 'Operação' }]
      : []),
    ...(can(permissions, 'scheduling.own.read')
      ? [{ key: 'minha-agenda', label: t('agenda.myAgendaNav'), href: '/minha-agenda', icon: <EventOutlinedIcon />, primary: !can(permissions, 'scheduling.appointments.read'), group: 'Operação' }]
      : []),
    ...(can(permissions, 'scheduling.appointments.read')
      ? [{ key: 'agenda', label: t('agenda.nav'), href: '/agenda', icon: <EventOutlinedIcon />, primary: true, group: 'Operação' }]
      : []),
    ...(can(permissions, 'crm.crm.read')
      ? [{ key: 'crm', label: t('crm.nav'), href: '/crm', icon: <HandshakeOutlinedIcon />, group: 'Operação' }]
      : []),
    ...(can(permissions, 'serviceorders.own.read') && !can(permissions, 'serviceorders.orders.read')
      ? [{ key: 'minhas-os', label: t('serviceOrders.myNav'), href: '/minhas-os', icon: <BuildOutlinedIcon />, primary: true, group: 'Operação' }]
      : []),
    ...(can(permissions, 'serviceorders.orders.read')
      ? [{ key: 'ordens-servico', label: t('serviceOrders.nav'), href: '/ordens-servico', icon: <BuildOutlinedIcon />, primary: true, group: 'Operação' }]
      : []),
    ...(can(permissions, 'foodservice.tables.read')
      ? [{ key: 'salao', label: t('dining.nav'), href: '/salao', icon: <TableRestaurantIcon />, primary: true, group: 'Operação' }]
      : []),
    ...(can(permissions, 'foodservice.orders.read')
      ? [{ key: 'encomendas', label: t('preorders.nav'), href: '/encomendas', icon: <CakeOutlinedIcon />, group: 'Operação' }]
      : []),
    ...(can(permissions, 'foodservice.kds.read')
      ? [{ key: 'cozinha', label: t('dining.kitchenNav'), href: '/cozinha', icon: <SoupKitchenIcon />, group: 'Operação' }]
      : []),
    ...(['pos.terminals.manage', 'pos.reports.read'].some((p) => can(permissions, p))
      ? [{ key: 'caixas', label: t('posAdmin.nav'), href: '/caixas', icon: <CalculateOutlinedIcon />, group: 'Operação' }]
      : []),
    ...(['fiscal.documents.read', 'fiscal.config.manage', 'fiscal.exports.read'].some((p) => can(permissions, p))
      ? [{ key: 'fiscal', label: t('fiscal.nav'), href: '/fiscal', icon: <RequestQuoteOutlinedIcon />, group: 'Operação' }]
      : []),
    ...(can(permissions, 'ecommerce.storefront.manage')
      ? [{ key: 'loja', label: t('storeAdmin.nav'), href: '/loja', icon: <StorefrontOutlinedIcon />, group: 'Operação' }]
      : []),
    ...(can(permissions, 'identity.users.read')
      ? [{ key: 'equipe', label: 'Equipe', href: '/configuracoes/equipe', icon: <GroupsOutlinedIcon />, group: 'Conta' }]
      : []),
    { key: 'configuracoes', label: t('nav.settings'), href: '/configuracoes', icon: <SettingsOutlinedIcon />, group: 'Conta' },
  ];
  const visible = withActiveModules(items, context?.modules);
  const active = [...items].sort((a, b) => b.href.length - a.href.length).find((i) => i.href !== '/inicio' && pathname.startsWith(i.href))?.key ?? 'inicio';

  const switchTenant = async (tenantId: string) => {
    setAnchor(null);
    if (tenantId === context?.tenantId) return;
    const response = await fetch('/api/auth/switch-tenant', { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ tenantId }) });
    if (response.ok) window.location.href = '/inicio';
  };

  const logout = async () => {
    await fetch('/api/auth/logout', { method: 'POST' });
    router.replace('/login');
  };

  const brand = (
    <Box sx={{ display: 'flex', alignItems: 'center', gap: 1, minWidth: 0 }}>
      {logoUrl && <Box component="img" src={logoUrl} alt="" sx={{ height: 32, width: 32, objectFit: 'contain', borderRadius: 1 }} />}
      <Typography variant="h6" noWrap>
        {tenantName ?? context?.tenantName ?? 'Minha empresa'}
      </Typography>
    </Box>
  );

  return (
    <AppShell
      brand={brand}
      items={visible}
      activeKey={active}
      onNavigate={(item) => router.push(item.href)}
      headerActions={
        <>
          <EstablishmentSelector />
          <CommandPalette items={visible} permissions={permissions} />
          <IconButton aria-label="Minha conta" onClick={(e) => setAnchor(e.currentTarget)}>
            <Avatar sx={{ width: 32, height: 32, bgcolor: 'primary.main', fontSize: 14 }}>{(context?.name ?? '?').slice(0, 1).toUpperCase()}</Avatar>
          </IconButton>
          <Menu anchorEl={anchor} open={!!anchor} onClose={() => setAnchor(null)} anchorOrigin={{ vertical: 'bottom', horizontal: 'right' }} transformOrigin={{ vertical: 'top', horizontal: 'right' }}>
            <Box sx={{ px: 2, py: 1 }}>
              <Typography variant="subtitle2">{context?.name}</Typography>
              <Typography variant="body2" color="text.secondary">{context?.email ?? context?.phone}</Typography>
            </Box>
            {(context?.tenants.length ?? 0) > 1 && <Divider />}
            {(context?.tenants.length ?? 0) > 1 &&
              context!.tenants.map((option) => (
                <MenuItem key={option.tenantId} onClick={() => switchTenant(option.tenantId)}>
                  <ListItemIcon>{option.tenantId === context?.tenantId && <CheckIcon fontSize="small" />}</ListItemIcon>
                  <ListItemText>{option.name ?? option.tenantId.slice(0, 8)}</ListItemText>
                </MenuItem>
              ))}
            <Divider />
            <MenuItem onClick={() => { setAnchor(null); router.push('/configuracoes/minha-conta'); }}>
              <ListItemIcon><PersonOutlineIcon fontSize="small" /></ListItemIcon>
              <ListItemText>Minha conta</ListItemText>
            </MenuItem>
            <MenuItem onClick={logout}>
              <ListItemIcon><LogoutIcon fontSize="small" /></ListItemIcon>
              <ListItemText>Sair</ListItemText>
            </MenuItem>
          </Menu>
        </>
      }
    >
      <OfflineBanner />
      {children}
    </AppShell>
  );
}
