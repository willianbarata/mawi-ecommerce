'use client';

import Alert from '@mui/material/Alert';
import Button from '@mui/material/Button';
import Grid from '@mui/material/Grid';
import MenuItem from '@mui/material/MenuItem';
import Snackbar from '@mui/material/Snackbar';
import Stack from '@mui/material/Stack';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import { saveStorefrontAdmin, type SaveStorefrontConfigRequest } from '@mawi/api-client';
import { ErrorState, LoadingSkeleton, PageContainer, PageHeader, PhoneField, StickyActionBar } from '@mawi/ui';
import { useTranslations } from 'next-intl';
import { useRouter } from 'next/navigation';
import { useEffect, useState } from 'react';
import { apiMessage, useStore } from '@/features/storefront/store';

const TYPES = ['Ecommerce', 'WhatsAppCatalog', 'Showcase'] as const;

const EMPTY: SaveStorefrontConfigRequest = {
  name: '', description: null, type: 'Ecommerce', primaryDomain: '', customDomain: null, establishmentId: null, whatsAppNumber: null,
  defaultSeoTitle: null, defaultSeoDescription: null, metaPixelId: null, googleAnalyticsId: null, googleAdsId: null, tikTokPixelId: null,
};

const HOST = /^(?=.{3,253}$)([a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?\.)+[a-z]{2,}$/;

/** Dados da loja, domínio, WhatsApp, SEO e pixels (F4-FE-10). Também cria a loja na primeira vez. */
export default function LojaDadosPage() {
  const t = useTranslations('storeAdmin');
  const router = useRouter();
  const { store, loading, error, refresh } = useStore();
  const [form, setForm] = useState<SaveStorefrontConfigRequest>(EMPTY);
  const [saving, setSaving] = useState(false);
  const [failure, setFailure] = useState<string | null>(null);
  const [saved, setSaved] = useState(false);

  useEffect(() => {
    if (!store) return;
    setForm({
      name: store.name, description: store.description, type: store.type, primaryDomain: store.primaryDomain, customDomain: store.customDomain, establishmentId: null,
      whatsAppNumber: store.whatsAppNumber, defaultSeoTitle: store.defaultSeoTitle, defaultSeoDescription: store.defaultSeoDescription,
      metaPixelId: store.metaPixelId, googleAnalyticsId: store.googleAnalyticsId, googleAdsId: store.googleAdsId, tikTokPixelId: store.tikTokPixelId,
    });
  }, [store]);

  if (loading) return <PageContainer><LoadingSkeleton /></PageContainer>;
  if (error) return <PageContainer><ErrorState onRetry={() => void refresh()} /></PageContainer>;

  const set = (patch: Partial<SaveStorefrontConfigRequest>) => setForm((f) => ({ ...f, ...patch }));
  const text = (field: keyof SaveStorefrontConfigRequest) => ({
    value: (form[field] as string | null) ?? '',
    onChange: (e: React.ChangeEvent<HTMLInputElement>) => set({ [field]: e.target.value || null } as Partial<SaveStorefrontConfigRequest>),
  });
  const domain = form.primaryDomain.trim().toLowerCase();
  const custom = (form.customDomain ?? '').trim().toLowerCase();
  const invalidDomain = domain.length > 0 && !HOST.test(domain);
  const invalidCustom = custom.length > 0 && !HOST.test(custom);
  const canSave = form.name.trim().length > 1 && HOST.test(domain) && !invalidCustom;

  const save = async () => {
    setSaving(true);
    setFailure(null);
    try {
      await saveStorefrontAdmin({ ...form, name: form.name.trim(), primaryDomain: domain, customDomain: custom || null });
      await refresh();
      setSaved(true);
      if (!store) router.push('/loja');
    } catch (e) {
      setFailure(apiMessage(e, t('saveError')));
    } finally {
      setSaving(false);
    }
  };

  return (
    <PageContainer>
      <PageHeader title={t('sections.settings')} onBack={store ? () => router.push('/loja') : undefined} />
      {!store && (
        <Alert severity="info" sx={{ mb: 2 }}>
          <strong>{t('notCreated')}</strong> — {t('notCreatedHint')}
        </Alert>
      )}
      <Stack spacing={3} sx={{ maxWidth: 760 }}>
        <Grid container spacing={2}>
          <Grid size={{ xs: 12, sm: 7 }}>
            <TextField label={t('settings.name')} value={form.name} onChange={(e) => set({ name: e.target.value })} required fullWidth />
          </Grid>
          <Grid size={{ xs: 12, sm: 5 }}>
            <TextField select label={t('settings.type')} value={form.type} onChange={(e) => set({ type: e.target.value })} fullWidth>
              {TYPES.map((type) => <MenuItem key={type} value={type}>{t(`settings.types.${type}`)}</MenuItem>)}
            </TextField>
          </Grid>
          <Grid size={12}>
            <TextField label={t('settings.description')} {...text('description')} multiline minRows={2} fullWidth />
          </Grid>
          <Grid size={{ xs: 12, sm: 6 }}>
            <TextField label={t('settings.primaryDomain')} value={form.primaryDomain} onChange={(e) => set({ primaryDomain: e.target.value })} error={invalidDomain} helperText={t('settings.primaryDomainHint')} required fullWidth inputProps={{ autoCapitalize: 'none', spellCheck: false }} />
          </Grid>
          <Grid size={{ xs: 12, sm: 6 }}>
            <TextField label={t('settings.customDomain')} {...text('customDomain')} error={invalidCustom} helperText={t('settings.customDomainHint')} fullWidth inputProps={{ autoCapitalize: 'none', spellCheck: false }} />
          </Grid>
          <Grid size={{ xs: 12, sm: 6 }}>
            <PhoneField label={t('settings.whatsApp')} value={form.whatsAppNumber ?? ''} onChange={(v: string) => set({ whatsAppNumber: v || null })} helperText={t('settings.whatsAppHint')} fullWidth />
          </Grid>
        </Grid>

        <Stack spacing={2}>
          <Typography variant="subtitle1">{t('settings.seo')}</Typography>
          <TextField label={t('settings.seoTitle')} {...text('defaultSeoTitle')} inputProps={{ maxLength: 70 }} fullWidth />
          <TextField label={t('settings.seoDescription')} {...text('defaultSeoDescription')} inputProps={{ maxLength: 160 }} multiline minRows={2} fullWidth />
        </Stack>

        <Stack spacing={2}>
          <Typography variant="subtitle1">{t('settings.pixels')}</Typography>
          <Grid container spacing={2}>
            <Grid size={{ xs: 12, sm: 6 }}><TextField label={t('settings.metaPixel')} {...text('metaPixelId')} fullWidth /></Grid>
            <Grid size={{ xs: 12, sm: 6 }}><TextField label={t('settings.googleAnalytics')} {...text('googleAnalyticsId')} fullWidth /></Grid>
            <Grid size={{ xs: 12, sm: 6 }}><TextField label={t('settings.googleAds')} {...text('googleAdsId')} fullWidth /></Grid>
            <Grid size={{ xs: 12, sm: 6 }}><TextField label={t('settings.tiktokPixel')} {...text('tikTokPixelId')} fullWidth /></Grid>
          </Grid>
        </Stack>
        {failure && <Alert severity="error">{failure}</Alert>}
      </Stack>
      <StickyActionBar>
        <Button variant="contained" onClick={save} disabled={!canSave || saving}>{t('save')}</Button>
      </StickyActionBar>
      <Snackbar open={saved} autoHideDuration={3000} onClose={() => setSaved(false)} message={t('saved')} />
    </PageContainer>
  );
}
