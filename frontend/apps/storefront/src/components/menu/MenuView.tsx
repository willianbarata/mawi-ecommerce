'use client';

import ShoppingBagIcon from '@mui/icons-material/ShoppingBag';
import Alert from '@mui/material/Alert';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Card from '@mui/material/Card';
import CardActionArea from '@mui/material/CardActionArea';
import Chip from '@mui/material/Chip';
import Container from '@mui/material/Container';
import Paper from '@mui/material/Paper';
import Stack from '@mui/material/Stack';
import Tab from '@mui/material/Tab';
import Tabs from '@mui/material/Tabs';
import Typography from '@mui/material/Typography';
import type { PublicMenuDto, PublicMenuItemDto } from '@orbe/api-client';
import { EmptyState, SearchField } from '@orbe/ui';
import { formatMoney } from '@orbe/utils';
import NextLink from 'next/link';
import { useEffect, useMemo, useRef, useState } from 'react';
import { t } from '@/lib/i18n';
import { badgeKeys, bagCount, bagEstimate, normalize, startingPrice } from '@/lib/menu';
import { MenuItemDialog } from './MenuItemDialog';
import { useMenuBag } from './useMenuBag';

/** Cardápio público (F5-FE-01): abas de categoria com scroll spy, busca, selos e produto em tela própria. */
export function MenuView({ menu, host }: { menu: PublicMenuDto; host: string }) {
  const [query, setQuery] = useState('');
  const [active, setActive] = useState(menu.categories[0]?.id ?? '');
  const [selected, setSelected] = useState<PublicMenuItemDto | null>(null);
  const { bag, add } = useMenuBag(host);
  const sections = useRef<Record<string, HTMLElement | null>>({});
  const canOrder = !menu.storePaused && (menu.isOpen || menu.allowScheduling);

  const categories = useMemo(() => {
    const q = normalize(query.trim());
    if (!q) return menu.categories;
    return menu.categories
      .map((c) => ({ ...c, items: c.items.filter((i) => normalize(`${i.name} ${i.description ?? ''}`).includes(q)) }))
      .filter((c) => c.items.length > 0);
  }, [menu, query]);

  // Scroll spy: a aba ativa acompanha a categoria visível.
  useEffect(() => {
    const observer = new IntersectionObserver(
      (entries) => {
        const visible = entries.filter((e) => e.isIntersecting).sort((a, b) => a.boundingClientRect.top - b.boundingClientRect.top)[0];
        if (visible) setActive(visible.target.id.replace('cat-', ''));
      },
      { rootMargin: '-120px 0px -60% 0px' },
    );
    Object.values(sections.current).forEach((el) => el && observer.observe(el));
    return () => observer.disconnect();
  }, [categories]);

  const goTo = (id: string) => {
    setActive(id);
    sections.current[id]?.scrollIntoView({ behavior: 'smooth', block: 'start' });
  };

  const count = bagCount(bag);

  return (
    <Box sx={{ pb: count > 0 ? 12 : 4 }}>
      <Container maxWidth="md" sx={{ pt: 2 }}>
        <Typography variant="h4" component="h1" fontWeight={700} gutterBottom>
          {t('menu.title')}
        </Typography>
        <Stack direction="row" spacing={1} flexWrap="wrap" useFlexGap sx={{ mb: 2 }}>
          <Chip color={menu.isOpen ? 'success' : 'default'} label={menu.isOpen ? t('menu.openNow') : t('menu.closedNow')} />
          <Chip variant="outlined" label={t('menu.eta', { min: menu.prepTimeMinMinutes, max: menu.prepTimeMaxMinutes })} />
          {menu.minimumOrder > 0 && <Chip variant="outlined" label={t('menu.minimumOrder', { value: formatMoney(menu.minimumOrder) })} />}
          {!menu.deliveryAvailable && <Chip variant="outlined" color="warning" label={t('menu.deliveryOff')} />}
        </Stack>
        {menu.storePaused && <Alert severity="warning" sx={{ mb: 2 }}>{menu.pauseMessage ?? t('menu.paused')}</Alert>}
        {!menu.storePaused && !menu.isOpen && menu.allowScheduling && <Alert severity="info" sx={{ mb: 2 }}>{t('menu.scheduleOnly')}</Alert>}
        <SearchField value={query} onChange={setQuery} placeholder={t('menu.search')} />
      </Container>

      {categories.length > 0 && (
        <Paper square elevation={0} sx={{ position: 'sticky', top: 0, zIndex: 2, borderBottom: 1, borderColor: 'divider', mt: 2 }}>
          <Container maxWidth="md" disableGutters>
            <Tabs value={categories.some((c) => c.id === active) ? active : false} onChange={(_, v: string) => goTo(v)} variant="scrollable" scrollButtons="auto" allowScrollButtonsMobile>
              {categories.map((c) => (
                <Tab key={c.id} value={c.id} label={c.name} />
              ))}
            </Tabs>
          </Container>
        </Paper>
      )}

      <Container maxWidth="md" sx={{ pt: 2 }}>
        {menu.categories.length === 0 && <EmptyState title={t('menu.empty')} />}
        {menu.categories.length > 0 && categories.length === 0 && <EmptyState title={t('menu.noResults', { q: query })} />}
        <Stack spacing={4}>
          {categories.map((c) => (
            <Box key={c.id} id={`cat-${c.id}`} ref={(el: HTMLElement | null) => void (sections.current[c.id] = el)} component="section" sx={{ scrollMarginTop: 64 }}>
              <Typography variant="h6" component="h2" fontWeight={700} sx={{ mb: 1 }}>
                {c.name}
              </Typography>
              <Stack spacing={1.5}>
                {c.items.map((item) => {
                  const { price, fromLabel } = startingPrice(item);
                  return (
                    <Card key={item.id} variant="outlined" sx={{ opacity: item.available ? 1 : 0.55 }}>
                      <CardActionArea onClick={() => setSelected(item)} disabled={!item.available} sx={{ p: 1.5 }}>
                        <Stack direction="row" spacing={1.5}>
                          <Box sx={{ flex: 1, minWidth: 0 }}>
                            <Typography fontWeight={600}>{item.name}</Typography>
                            {item.description && (
                              <Typography variant="body2" color="text.secondary" sx={{ display: '-webkit-box', WebkitLineClamp: 2, WebkitBoxOrient: 'vertical', overflow: 'hidden' }}>
                                {item.description}
                              </Typography>
                            )}
                            <Stack direction="row" spacing={0.5} flexWrap="wrap" useFlexGap sx={{ mt: 0.5 }}>
                              {badgeKeys(item.tags).map((k) => (
                                <Chip key={k} size="small" label={t(k)} color={k === 'menu.tagSpicy' ? 'error' : k === 'menu.tagVegan' ? 'success' : 'default'} variant="outlined" />
                              ))}
                            </Stack>
                            <Stack direction="row" spacing={1} alignItems="baseline" sx={{ mt: 0.5 }}>
                              <Typography fontWeight={700} color="primary">
                                {item.available ? (fromLabel ? t('menu.from', { price: formatMoney(price) }) : formatMoney(price)) : t('menu.unavailable')}
                              </Typography>
                              {item.compareAtPrice && item.available && (
                                <Typography variant="body2" color="text.secondary" sx={{ textDecoration: 'line-through' }}>
                                  {formatMoney(item.compareAtPrice)}
                                </Typography>
                              )}
                            </Stack>
                          </Box>
                          {item.thumb && <Box component="img" src={item.thumb} alt="" loading="lazy" sx={{ width: 88, height: 88, objectFit: 'cover', borderRadius: 2, flexShrink: 0 }} />}
                        </Stack>
                      </CardActionArea>
                    </Card>
                  );
                })}
              </Stack>
            </Box>
          ))}
        </Stack>
      </Container>

      {count > 0 && (
        <Paper elevation={8} sx={{ position: 'fixed', left: 0, right: 0, bottom: 0, zIndex: 3, p: 1.5, pb: 'calc(12px + env(safe-area-inset-bottom))' }}>
          <Container maxWidth="md" disableGutters>
            <Button component={NextLink} href="/cardapio/checkout" variant="contained" size="large" fullWidth startIcon={<ShoppingBagIcon />}>
              {t('menu.seeBag', { total: formatMoney(bagEstimate(bag)) })} · {count === 1 ? t('menu.bagItemsOne') : t('menu.bagItems', { count })}
            </Button>
          </Container>
        </Paper>
      )}

      {selected && (
        <MenuItemDialog
          item={selected}
          canOrder={canOrder}
          onClose={() => setSelected(null)}
          onAdd={(line) => {
            add(line);
            setSelected(null);
          }}
        />
      )}
    </Box>
  );
}
