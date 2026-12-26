'use client';

import Alert from '@mui/material/Alert';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import FormControlLabel from '@mui/material/FormControlLabel';
import Grid from '@mui/material/Grid';
import MenuItem from '@mui/material/MenuItem';
import Stack from '@mui/material/Stack';
import Switch from '@mui/material/Switch';
import TextField from '@mui/material/TextField';
import AddIcon from '@mui/icons-material/Add';
import {
  createStorefrontBanner,
  deleteStorefrontBanner,
  getListStorefrontBannersQueryKey,
  okData,
  updateStorefrontBanner,
  useListStorefrontBanners,
  type SaveStorefrontBannerRequest,
  type StorefrontBannerAdminDto,
} from '@mawi/api-client';
import { EmptyState, PageContainer, PageHeader, ResponsiveDialog, ResponsiveList, StatusChip } from '@mawi/ui';
import { useQueryClient } from '@tanstack/react-query';
import { useTranslations } from 'next-intl';
import { useRouter } from 'next/navigation';
import { useState } from 'react';
import { BrandImageField, isUploadedImage } from '@/features/branding/BrandImageField';
import { apiMessage } from '@/features/storefront/store';

const POSITIONS = ['Hero', 'TopBar', 'Middle', 'Popup'] as const;
type Draft = SaveStorefrontBannerRequest & { id: string | null };
const EMPTY: Draft = { id: null, title: '', subtitle: null, imageUrl: '', mobileImageUrl: null, linkUrl: null, buttonText: null, position: 'Hero', sortOrder: 0, isActive: true, startsAt: null, endsAt: null };

const toDate = (v: string | null | undefined) => (v ? v.slice(0, 10) : '');

/** Banners da loja (F4-FE-10): topo da home, faixa de aviso, meio da página e pop-up, com período de exibição. */
export default function LojaBannersPage() {
  const t = useTranslations('storeAdmin');
  const router = useRouter();
  const query = useListStorefrontBanners();
  const banners = [...(okData(query.data) ?? [])].sort((a, b) => a.position.localeCompare(b.position) || a.sortOrder - b.sortOrder);
  const [editing, setEditing] = useState<Draft | null>(null);

  const open = (b?: StorefrontBannerAdminDto) => setEditing(b ? { ...b } : { ...EMPTY, sortOrder: banners.length });

  return (
    <PageContainer>
      <PageHeader title={t('sections.banners')} onBack={() => router.push('/loja')} actions={<Button variant="contained" startIcon={<AddIcon />} onClick={() => open()}>{t('banners.new')}</Button>} />
      <ResponsiveList
        rows={banners}
        getRowId={(r) => r.id}
        loading={query.isLoading}
        error={query.isError}
        onRetry={() => query.refetch()}
        onRowClick={(r) => open(r)}
        empty={<EmptyState title={t('banners.empty')} description={t('banners.emptyHint')} action={<Button variant="contained" onClick={() => open()}>{t('banners.new')}</Button>} />}
        columns={[
          { field: 'imageUrl', headerName: '', flex: 0.5, mobile: 'hidden', render: (r) => (r.imageUrl ? <Box component="img" src={r.imageUrl} alt="" sx={{ width: 64, height: 36, objectFit: 'cover', borderRadius: 0.5 }} /> : null) },
          { field: 'title', headerName: t('banners.title'), flex: 2, mobile: 'title' },
          { field: 'position', headerName: t('banners.position'), flex: 1.4, mobile: 'subtitle', render: (r) => t(`banners.positions.${r.position as 'Hero'}`) },
          { field: 'isActive', headerName: '', flex: 0.8, mobile: 'meta', render: (r) => <StatusChip label={r.isActive ? t('active') : t('inactive')} tone={r.isActive ? 'success' : 'neutral'} /> },
        ]}
      />
      {editing && <BannerDialog draft={editing} onClose={() => setEditing(null)} />}
    </PageContainer>
  );
}

function BannerDialog({ draft, onClose }: { draft: Draft; onClose: () => void }) {
  const t = useTranslations('storeAdmin');
  const queryClient = useQueryClient();
  const [d, setD] = useState<Draft>(draft);
  const [failure, setFailure] = useState<string | null>(null);
  const set = (patch: Partial<Draft>) => setD((x) => ({ ...x, ...patch }));
  const needsImage = d.position !== 'TopBar';
  const canSave = d.title.trim().length > 0 && (!needsImage || d.imageUrl.trim().length > 0);

  const done = async () => {
    await queryClient.invalidateQueries({ queryKey: getListStorefrontBannersQueryKey() });
    onClose();
  };

  const save = async () => {
    setFailure(null);
    const { id, ...body } = d;
    const payload: SaveStorefrontBannerRequest = {
      ...body,
      title: body.title.trim(),
      subtitle: body.subtitle || null,
      mobileImageUrl: body.mobileImageUrl || null,
      linkUrl: body.linkUrl || null,
      buttonText: body.buttonText || null,
      startsAt: body.startsAt ? `${toDate(body.startsAt)}T00:00:00-03:00` : null,
      endsAt: body.endsAt ? `${toDate(body.endsAt)}T23:59:59-03:00` : null,
    };
    try {
      if (id) await updateStorefrontBanner(id, payload);
      else await createStorefrontBanner(payload);
      await done();
    } catch (e) {
      setFailure(apiMessage(e, t('saveError')));
    }
  };

  const remove = async () => {
    if (!d.id || !window.confirm(t('confirmDelete', { name: d.title }))) return;
    try {
      await deleteStorefrontBanner(d.id);
      await done();
    } catch (e) {
      setFailure(apiMessage(e, t('saveError')));
    }
  };

  return (
    <ResponsiveDialog
      open
      title={d.id ? d.title : t('banners.new')}
      onClose={onClose}
      actions={
        <>
          {d.id && <Button color="error" onClick={remove} sx={{ mr: 'auto' }}>{t('delete')}</Button>}
          <Button onClick={onClose}>{t('cancel')}</Button>
          <Button variant="contained" onClick={save} disabled={!canSave}>{t('save')}</Button>
        </>
      }
    >
      <Stack spacing={2} sx={{ pt: 1, minWidth: { sm: 460 } }}>
        <TextField select label={t('banners.position')} value={d.position} onChange={(e) => set({ position: e.target.value })}>
          {POSITIONS.map((p) => <MenuItem key={p} value={p}>{t(`banners.positions.${p}`)}</MenuItem>)}
        </TextField>
        <TextField label={t('banners.title')} value={d.title} onChange={(e) => set({ title: e.target.value })} required />
        <TextField label={t('banners.subtitle')} value={d.subtitle ?? ''} onChange={(e) => set({ subtitle: e.target.value })} />
        {needsImage && (
          <>
            <BrandImageField label={`${t('banners.image')} *`} hint={t('banners.imageHint')} size="large" value={d.imageUrl} onChange={(url) => set({ imageUrl: url ?? '' })} />
            {!isUploadedImage(d.imageUrl) && (
              <TextField label={t('banners.imageUrl')} value={d.imageUrl} onChange={(e) => set({ imageUrl: e.target.value })} inputProps={{ inputMode: 'url' }} />
            )}
            <BrandImageField label={t('banners.mobileImage')} hint={t('banners.mobileImageHint')} size="large" value={d.mobileImageUrl} onChange={(url) => set({ mobileImageUrl: url })} />
          </>
        )}
        <Grid container spacing={2}>
          <Grid size={{ xs: 12, sm: 7 }}><TextField label={t('banners.linkUrl')} value={d.linkUrl ?? ''} onChange={(e) => set({ linkUrl: e.target.value })} fullWidth /></Grid>
          <Grid size={{ xs: 12, sm: 5 }}><TextField label={t('banners.buttonText')} value={d.buttonText ?? ''} onChange={(e) => set({ buttonText: e.target.value })} fullWidth /></Grid>
          <Grid size={4}><TextField type="number" label={t('banners.order')} value={d.sortOrder} onChange={(e) => set({ sortOrder: Number(e.target.value) || 0 })} fullWidth /></Grid>
          <Grid size={4}><TextField type="date" label={t('banners.startsAt')} value={toDate(d.startsAt)} onChange={(e) => set({ startsAt: e.target.value || null })} slotProps={{ inputLabel: { shrink: true } }} fullWidth /></Grid>
          <Grid size={4}><TextField type="date" label={t('banners.endsAt')} value={toDate(d.endsAt)} onChange={(e) => set({ endsAt: e.target.value || null })} slotProps={{ inputLabel: { shrink: true } }} fullWidth /></Grid>
        </Grid>
        <FormControlLabel control={<Switch checked={d.isActive} onChange={(e) => set({ isActive: e.target.checked })} />} label={t('active')} />
        {failure && <Alert severity="error">{failure}</Alert>}
      </Stack>
    </ResponsiveDialog>
  );
}
