'use client';

import Alert from '@mui/material/Alert';
import Button from '@mui/material/Button';
import Card from '@mui/material/Card';
import CardActionArea from '@mui/material/CardActionArea';
import CardContent from '@mui/material/CardContent';
import Grid from '@mui/material/Grid';
import Stack from '@mui/material/Stack';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import ArticleOutlinedIcon from '@mui/icons-material/ArticleOutlined';
import CampaignOutlinedIcon from '@mui/icons-material/CampaignOutlined';
import GavelOutlinedIcon from '@mui/icons-material/GavelOutlined';
import LocalShippingOutlinedIcon from '@mui/icons-material/LocalShippingOutlined';
import MenuOutlinedIcon from '@mui/icons-material/MenuOutlined';
import OpenInNewIcon from '@mui/icons-material/OpenInNew';
import PaletteOutlinedIcon from '@mui/icons-material/PaletteOutlined';
import ShoppingBagOutlinedIcon from '@mui/icons-material/ShoppingBagOutlined';
import StorefrontOutlinedIcon from '@mui/icons-material/StorefrontOutlined';
import ViewCarouselOutlinedIcon from '@mui/icons-material/ViewCarouselOutlined';
import { publishStorefront, setStorefrontMaintenance, unpublishStorefront } from '@mawi/api-client';
import { ErrorState, LoadingSkeleton, PageContainer, PageHeader, ResponsiveDialog, StatusChip } from '@mawi/ui';
import { useTranslations } from 'next-intl';
import NextLink from 'next/link';
import { useRouter } from 'next/navigation';
import { useEffect, useState, type ReactNode } from 'react';
import { apiMessage, storeUrl, useStore } from '@/features/storefront/store';

const TONE: Record<string, 'success' | 'warning' | 'neutral'> = { Published: 'success', Maintenance: 'warning', Draft: 'neutral' };

/** Loja virtual (F4-FE-09/10): situação da loja e atalhos para cada parte da configuração. */
export default function LojaPage() {
  const t = useTranslations('storeAdmin');
  const router = useRouter();
  const { store, loading, error, refresh } = useStore();
  const [busy, setBusy] = useState(false);
  const [failure, setFailure] = useState<string | null>(null);
  const [maintenance, setMaintenance] = useState<string | null>(null);

  // Sem loja ainda: o primeiro passo é preencher os dados.
  useEffect(() => {
    if (store === null) router.replace('/loja/dados');
  }, [store, router]);

  if (loading || store === null) return <PageContainer><LoadingSkeleton /></PageContainer>;
  if (error) return <PageContainer><ErrorState onRetry={() => void refresh()} /></PageContainer>;
  if (!store) return null;

  const run = async (call: () => Promise<unknown>) => {
    setBusy(true);
    setFailure(null);
    try {
      await call();
      await refresh();
    } catch (e) {
      setFailure(apiMessage(e, t('saveError')));
    } finally {
      setBusy(false);
    }
  };

  const sections: { href: string; title: string; hint: string; icon: ReactNode }[] = [
    { href: '/loja/dados', title: t('sections.settings'), hint: t('sections.settingsHint'), icon: <StorefrontOutlinedIcon /> },
    { href: '/loja/aparencia', title: t('sections.theme'), hint: t('sections.themeHint'), icon: <PaletteOutlinedIcon /> },
    { href: '/loja/banners', title: t('sections.banners'), hint: t('sections.bannersHint'), icon: <ViewCarouselOutlinedIcon /> },
    { href: '/loja/paginas', title: t('sections.pages'), hint: t('sections.pagesHint'), icon: <ArticleOutlinedIcon /> },
    { href: '/loja/menus', title: t('sections.menus'), hint: t('sections.menusHint'), icon: <MenuOutlinedIcon /> },
    { href: '/loja/politicas', title: t('sections.policies'), hint: t('sections.policiesHint'), icon: <GavelOutlinedIcon /> },
    { href: '/loja/frete', title: t('sections.shipping'), hint: t('sections.shippingHint'), icon: <LocalShippingOutlinedIcon /> },
    { href: '/loja/marketing', title: t('sections.marketing'), hint: t('sections.marketingHint'), icon: <CampaignOutlinedIcon /> },
    { href: '/loja/google', title: t('sections.google'), hint: t('sections.googleHint'), icon: <ShoppingBagOutlinedIcon /> },
  ];

  return (
    <PageContainer>
      <PageHeader
        title={store.name}
        subtitle={store.customDomain || store.primaryDomain}
        actions={<StatusChip label={t(`status.${store.status}` as 'status.Draft')} tone={TONE[store.status] ?? 'neutral'} />}
      />
      <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1} sx={{ mb: 3 }}>
        {store.status === 'Published' ? (
          <Button variant="outlined" disabled={busy} onClick={() => run(() => unpublishStorefront())}>{t('unpublish')}</Button>
        ) : (
          <Button variant="contained" disabled={busy} onClick={() => run(() => publishStorefront())}>{t('publish')}</Button>
        )}
        <Button variant="outlined" disabled={busy} onClick={() => setMaintenance(store.maintenanceMessage ?? '')}>{t('maintenance')}</Button>
        <Button variant="text" endIcon={<OpenInNewIcon />} href={storeUrl(store)} target="_blank" rel="noopener">{t('open')}</Button>
      </Stack>
      {failure && <Alert severity="error" sx={{ mb: 2 }}>{failure}</Alert>}

      <Grid container spacing={2}>
        {sections.map((s) => (
          <Grid key={s.href} size={{ xs: 12, sm: 6, md: 4 }}>
            <Card sx={{ height: '100%' }}>
              <CardActionArea component={NextLink} href={s.href} sx={{ height: '100%' }}>
                <CardContent>
                  <Stack direction="row" spacing={1.5} sx={{ alignItems: 'center', mb: 1, color: 'primary.main' }}>
                    {s.icon}
                    <Typography variant="subtitle1" color="text.primary">{s.title}</Typography>
                  </Stack>
                  <Typography variant="body2" color="text.secondary">{s.hint}</Typography>
                </CardContent>
              </CardActionArea>
            </Card>
          </Grid>
        ))}
      </Grid>

      {maintenance !== null && (
        <ResponsiveDialog
          open
          title={t('maintenance')}
          onClose={() => setMaintenance(null)}
          actions={
            <>
              <Button onClick={() => setMaintenance(null)}>{t('cancel')}</Button>
              <Button variant="contained" disabled={busy} onClick={async () => { await run(() => setStorefrontMaintenance({ message: maintenance || null })); setMaintenance(null); }}>{t('save')}</Button>
            </>
          }
        >
          <TextField label={t('maintenanceMessage')} value={maintenance} onChange={(e) => setMaintenance(e.target.value)} helperText={t('maintenanceHint')} multiline minRows={2} fullWidth sx={{ mt: 1 }} />
        </ResponsiveDialog>
      )}
    </PageContainer>
  );
}
