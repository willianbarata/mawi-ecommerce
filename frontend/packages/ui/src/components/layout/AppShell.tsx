'use client';

import AppBar from '@mui/material/AppBar';
import BottomNavigation from '@mui/material/BottomNavigation';
import BottomNavigationAction from '@mui/material/BottomNavigationAction';
import Box from '@mui/material/Box';
import Drawer from '@mui/material/Drawer';
import IconButton from '@mui/material/IconButton';
import List from '@mui/material/List';
import ListItemButton from '@mui/material/ListItemButton';
import ListItemIcon from '@mui/material/ListItemIcon';
import ListItemText from '@mui/material/ListItemText';
import ListSubheader from '@mui/material/ListSubheader';
import Paper from '@mui/material/Paper';
import Toolbar from '@mui/material/Toolbar';
import Typography from '@mui/material/Typography';
import useMediaQuery from '@mui/material/useMediaQuery';
import { useTheme } from '@mui/material/styles';
import MenuIcon from '@mui/icons-material/Menu';
import MoreHorizIcon from '@mui/icons-material/MoreHoriz';
import { ptBR } from '@mawi/i18n';
import { useState, type ReactNode } from 'react';

export interface NavItem {
  key: string;
  label: string;
  href: string;
  icon: ReactNode;
  /** Grupo no drawer do desktop (ex.: "Vendas", "Cadastros"). */
  group?: string;
  /** Exibir na bottom navigation do celular (no máximo 4). */
  primary?: boolean;
}

export interface AppShellProps {
  /** Logo/nome do tenant no topo. */
  brand: ReactNode;
  items: NavItem[];
  activeKey?: string;
  /** Renderiza o link (ex.: next/link) — o shell não depende de roteador. */
  onNavigate: (item: NavItem) => void;
  /** Ações do cabeçalho: busca global, unidade, notificações, avatar. */
  headerActions?: ReactNode;
  children: ReactNode;
}

export const DRAWER_WIDTH = 264;
export const BOTTOM_NAV_HEIGHT = 64;

/**
 * Estrutura do backoffice (docs/50 §3.3):
 * celular → bottom navigation com até 4 atalhos + "Mais" (drawer completo);
 * desktop (md+) → drawer lateral permanente com grupos.
 */
export function AppShell({ brand, items, activeKey, onNavigate, headerActions, children }: AppShellProps) {
  const theme = useTheme();
  const isDesktop = useMediaQuery(theme.breakpoints.up('md'), { noSsr: true });
  const [mobileMenuOpen, setMobileMenuOpen] = useState(false);
  const primaryItems = items.filter((i) => i.primary).slice(0, 4);
  const groups = [...new Set(items.map((i) => i.group ?? ''))];

  const navigate = (item: NavItem) => {
    setMobileMenuOpen(false);
    onNavigate(item);
  };

  const menu = (
    <Box component="nav" aria-label="Menu principal" sx={{ overflowY: 'auto', py: 1 }}>
      {groups.map((group) => (
        <List key={group || 'default'} subheader={group ? <ListSubheader disableSticky>{group}</ListSubheader> : undefined} dense={false}>
          {items
            .filter((i) => (i.group ?? '') === group)
            .map((item) => (
              <ListItemButton key={item.key} selected={item.key === activeKey} onClick={() => navigate(item)} sx={{ mx: 1, borderRadius: 1 }}>
                <ListItemIcon>{item.icon}</ListItemIcon>
                <ListItemText primary={item.label} />
              </ListItemButton>
            ))}
        </List>
      ))}
    </Box>
  );

  return (
    <Box sx={{ display: 'flex', minHeight: '100dvh', bgcolor: 'background.default' }}>
      <AppBar position="fixed" color="inherit" elevation={0} sx={{ borderBottom: 1, borderColor: 'divider', zIndex: (t) => t.zIndex.drawer + 1 }}>
        <Toolbar sx={{ gap: 1 }}>
          {!isDesktop && (
            <IconButton edge="start" aria-label={ptBR.common.more} onClick={() => setMobileMenuOpen(true)}>
              <MenuIcon />
            </IconButton>
          )}
          <Box sx={{ flexGrow: 1, minWidth: 0, display: 'flex', alignItems: 'center' }}>
            {typeof brand === 'string' ? (
              <Typography variant="h6" noWrap>
                {brand}
              </Typography>
            ) : (
              brand
            )}
          </Box>
          {headerActions}
        </Toolbar>
      </AppBar>

      {isDesktop ? (
        <Drawer variant="permanent" sx={{ width: DRAWER_WIDTH, flexShrink: 0, '& .MuiDrawer-paper': { width: DRAWER_WIDTH, boxSizing: 'border-box' } }}>
          <Toolbar />
          {menu}
        </Drawer>
      ) : (
        <Drawer open={mobileMenuOpen} onClose={() => setMobileMenuOpen(false)} sx={{ '& .MuiDrawer-paper': { width: '85vw', maxWidth: 320 } }}>
          {menu}
        </Drawer>
      )}

      <Box component="main" sx={{ flexGrow: 1, minWidth: 0, pt: { xs: 7, sm: 8 }, pb: isDesktop ? 0 : `${BOTTOM_NAV_HEIGHT + 8}px` }}>
        {children}
      </Box>

      {!isDesktop && primaryItems.length > 0 && (
        <Paper sx={{ position: 'fixed', bottom: 0, left: 0, right: 0, zIndex: (t) => t.zIndex.appBar, borderTop: 1, borderColor: 'divider', pb: 'env(safe-area-inset-bottom)' }}>
          <BottomNavigation
            showLabels
            value={primaryItems.some((i) => i.key === activeKey) ? activeKey : 'more'}
            sx={{ height: BOTTOM_NAV_HEIGHT }}
          >
            {primaryItems.map((item) => (
              <BottomNavigationAction key={item.key} value={item.key} label={item.label} icon={item.icon} onClick={() => navigate(item)} />
            ))}
            <BottomNavigationAction value="more" label={ptBR.common.more} icon={<MoreHorizIcon />} onClick={() => setMobileMenuOpen(true)} />
          </BottomNavigation>
        </Paper>
      )}
    </Box>
  );
}
