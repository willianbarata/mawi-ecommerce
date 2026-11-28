'use client';

import PersonOutlineIcon from '@mui/icons-material/PersonOutline';
import RestaurantMenuIcon from '@mui/icons-material/RestaurantMenu';
import SearchIcon from '@mui/icons-material/Search';
import ShoppingBagOutlinedIcon from '@mui/icons-material/ShoppingBagOutlined';
import WhatsAppIcon from '@mui/icons-material/WhatsApp';
import AppBar from '@mui/material/AppBar';
import Badge from '@mui/material/Badge';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Chip from '@mui/material/Chip';
import Container from '@mui/material/Container';
import Fab from '@mui/material/Fab';
import IconButton from '@mui/material/IconButton';
import InputBase from '@mui/material/InputBase';
import Link from '@mui/material/Link';
import Stack from '@mui/material/Stack';
import Toolbar from '@mui/material/Toolbar';
import Typography from '@mui/material/Typography';
import type { PublicCategoryDto, StorefrontPolicyPublicDto, StorefrontPublicDto } from '@orbe/api-client';
import { OrbeThemeProvider } from '@orbe/ui';
import { formatCnpj } from '@orbe/utils';
import NextLink from 'next/link';
import { useSearchParams } from 'next/navigation';
import type { ReactNode } from 'react';
import { t } from '@/lib/i18n';
import { brandFromTheme, parseMenu, whatsappLink } from '@/lib/theme';
import { CartDrawer } from './cart/CartDrawer';
import { CookieConsent } from './CookieConsent';
import { CartProvider, useCart } from './cart/CartProvider';

interface Props {
  store: StorefrontPublicDto;
  categories: PublicCategoryDto[];
  policies: StorefrontPolicyPublicDto[];
  hasMenu?: boolean;
  children: ReactNode;
}

/** Cabeçalho com busca e categorias, rodapé com políticas e botão flutuante do WhatsApp (mobile-first). */
export function StoreShell({ store, categories, policies, hasMenu = false, children }: Props) {
  const header = parseMenu(store.menus.find((m) => m.location === 'Header')?.itemsJson);
  const footer = parseMenu(store.menus.find((m) => m.location === 'Footer')?.itemsJson);
  const topBar = store.banners.find((b) => b.position === 'TopBar');
  const logo = store.theme?.logoUrl;

  return (
    <OrbeThemeProvider brand={brandFromTheme(store.theme)}>
      <CartProvider storefrontId={store.id}>
      <Box sx={{ minHeight: '100dvh', display: 'flex', flexDirection: 'column', bgcolor: store.theme?.backgroundColor ?? 'background.default' }}>
        {topBar && (
          <Box sx={{ bgcolor: 'secondary.main', color: 'secondary.contrastText', textAlign: 'center', py: 0.75, px: 2 }}>
            <Typography variant="body2" fontWeight={600}>
              {topBar.title}
              {topBar.subtitle ? ` · ${topBar.subtitle}` : ''}
            </Typography>
          </Box>
        )}
        <AppBar position="sticky" color="primary" elevation={1}>
          <Container maxWidth="lg" disableGutters>
            <Toolbar sx={{ gap: 2, flexWrap: { xs: 'wrap', md: 'nowrap' }, py: { xs: 1, md: 0 } }}>
              <Link component={NextLink} href="/" color="inherit" underline="none" sx={{ display: 'flex', alignItems: 'center', gap: 1, minWidth: 0 }}>
                {logo && <Box component="img" src={logo} alt="" sx={{ height: 36, maxWidth: 120, objectFit: 'contain' }} />}
                <Typography variant="h6" component="span" noWrap fontWeight={700}>
                  {store.name}
                </Typography>
              </Link>
              <SearchBox />
              <Stack direction="row" spacing={2} sx={{ display: { xs: 'none', md: 'flex' } }}>
                {header.map((item) => (
                  <Link key={item.url + item.label} component={NextLink} href={item.url} color="inherit" underline="hover" noWrap>
                    {item.label}
                  </Link>
                ))}
              </Stack>
              {hasMenu && (
                <Button component={NextLink} href="/cardapio" color="inherit" startIcon={<RestaurantMenuIcon />} sx={{ order: { xs: 2, md: 0 }, flexShrink: 0 }}>
                  {t('menu.title')}
                </Button>
              )}
              <IconButton component={NextLink} href="/conta" color="inherit" aria-label={t('account.open')} sx={{ order: { xs: 2, md: 0 }, ml: { xs: 'auto', md: 0 } }}>
                <PersonOutlineIcon />
              </IconButton>
              <CartButton />
            </Toolbar>
          </Container>
        </AppBar>

        {categories.length > 0 && (
          <Box component="nav" aria-label={t('store.categories')} sx={{ borderBottom: 1, borderColor: 'divider', bgcolor: 'background.paper' }}>
            <Container maxWidth="lg">
              <Stack direction="row" spacing={1} sx={{ overflowX: 'auto', py: 1.25, scrollbarWidth: 'none' }}>
                {categories.map((c) => (
                  <Chip key={c.id} label={c.name} component={NextLink} href={`/c/${c.slug}`} clickable variant="outlined" />
                ))}
              </Stack>
            </Container>
          </Box>
        )}

        <Box component="main" sx={{ flex: 1 }}>
          {children}
        </Box>

        <Box component="footer" sx={{ bgcolor: 'background.paper', borderTop: 1, borderColor: 'divider', mt: 6, py: 4 }}>
          <Container maxWidth="lg">
            <Stack direction={{ xs: 'column', md: 'row' }} spacing={3} justifyContent="space-between">
              <Box>
                <Typography fontWeight={700}>{store.name}</Typography>
                {store.description && (
                  <Typography variant="body2" color="text.secondary" sx={{ maxWidth: 420 }}>
                    {store.description}
                  </Typography>
                )}
              </Box>
              <Stack spacing={0.5}>
                {footer.map((item) => (
                  <Link key={item.url + item.label} component={NextLink} href={item.url} variant="body2">
                    {item.label}
                  </Link>
                ))}
                {policies.map((p) => (
                  <Link key={p.type} component={NextLink} href={`/politicas/${p.type}`} variant="body2" color="text.secondary">
                    {p.title}
                  </Link>
                ))}
              </Stack>
            </Stack>
            {store.company && (
              <Typography variant="caption" color="text.secondary" component="p" sx={{ mt: 3 }}>
                {[
                  store.company.name,
                  store.company.document ? t('store.cnpj', { cnpj: formatCnpj(store.company.document) }) : null,
                  store.company.addressLine,
                  store.company.email,
                  store.company.phone,
                ]
                  .filter(Boolean)
                  .join(' · ')}
              </Typography>
            )}
            <Typography variant="caption" color="text.secondary" component="p" sx={{ mt: store.company ? 0.5 : 3 }}>
              {t('store.rights', { year: new Date().getFullYear(), name: store.name })} · {t('store.poweredBy')}
            </Typography>
          </Container>
        </Box>

        {store.whatsAppNumber && (
          <Fab
            color="success"
            aria-label={t('store.whatsappCta')}
            href={whatsappLink(store.whatsAppNumber)}
            target="_blank"
            rel="noopener"
            sx={{ position: 'fixed', right: 16, bottom: 'calc(16px + env(safe-area-inset-bottom))', zIndex: (theme) => theme.zIndex.appBar - 1 }}
          >
            <WhatsAppIcon />
          </Fab>
        )}
      </Box>
      <CartDrawer />
      <CookieConsent googleAnalyticsId={store.googleAnalyticsId} metaPixelId={store.metaPixelId} />
      </CartProvider>
    </OrbeThemeProvider>
  );
}

function SearchBox() {
  const params = useSearchParams();
  return (
    <Box
      component="form"
      action="/busca"
      role="search"
      sx={{
        flex: 1,
        order: { xs: 3, md: 0 },
        minWidth: { xs: '100%', md: 240 },
        display: 'flex',
        alignItems: 'center',
        bgcolor: 'background.paper',
        color: 'text.primary',
        borderRadius: 1,
        px: 1.5,
      }}
    >
      <SearchIcon color="action" />
      <InputBase
        name="q"
        defaultValue={params.get('q') ?? ''}
        placeholder={t('store.search')}
        inputProps={{ 'aria-label': t('store.search'), enterKeyHint: 'search' }}
        sx={{ flex: 1, ml: 1, py: 0.75, fontSize: 16 }}
      />
    </Box>
  );
}

function CartButton() {
  const { count, setOpen } = useCart();
  return (
    <IconButton color="inherit" aria-label={t('cart.open')} onClick={() => setOpen(true)} sx={{ order: { xs: 2, md: 0 } }}>
      <Badge badgeContent={count} color="secondary">
        <ShoppingBagOutlinedIcon />
      </Badge>
    </IconButton>
  );
}
