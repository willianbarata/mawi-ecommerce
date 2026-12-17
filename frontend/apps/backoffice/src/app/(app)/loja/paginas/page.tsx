'use client';

import Alert from '@mui/material/Alert';
import Button from '@mui/material/Button';
import Card from '@mui/material/Card';
import CardContent from '@mui/material/CardContent';
import FormControlLabel from '@mui/material/FormControlLabel';
import IconButton from '@mui/material/IconButton';
import MenuItem from '@mui/material/MenuItem';
import Stack from '@mui/material/Stack';
import Switch from '@mui/material/Switch';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import AddIcon from '@mui/icons-material/Add';
import ArrowDownwardIcon from '@mui/icons-material/ArrowDownward';
import ArrowUpwardIcon from '@mui/icons-material/ArrowUpward';
import DeleteOutlineIcon from '@mui/icons-material/DeleteOutline';
import {
  createStorefrontPage,
  deleteStorefrontPage,
  getListStorefrontPagesQueryKey,
  okData,
  updateStorefrontPage,
  useListStorefrontPages,
  type BlockInput,
  type StorefrontPageAdminDto,
} from '@mawi/api-client';
import { EmptyState, PageContainer, PageHeader, ResponsiveDialog, ResponsiveList, StatusChip } from '@mawi/ui';
import { useQueryClient } from '@tanstack/react-query';
import { useTranslations } from 'next-intl';
import { useRouter } from 'next/navigation';
import { useState } from 'react';
import { apiMessage, isJsonObject, isSlug } from '@/features/storefront/store';

const BLOCK_TYPES = ['BannerCarousel', 'FeaturedProducts', 'CategoryShowcase', 'ProductGrid', 'Text', 'Image', 'Testimonials', 'MapHours', 'Instagram', 'Faq', 'WhatsAppCta'] as const;

interface Draft {
  id: string | null;
  slug: string;
  title: string;
  seoTitle: string;
  seoDescription: string;
  isPublished: boolean;
  isSystemPage: boolean;
  blocks: (BlockInput & { key: string })[];
}

const newKey = () => Math.random().toString(36).slice(2);

/** Páginas e blocos da loja (F4-FE-09/10): home e páginas institucionais montadas com blocos ordenáveis. */
export default function LojaPaginasPage() {
  const t = useTranslations('storeAdmin');
  const router = useRouter();
  const query = useListStorefrontPages();
  const pages = okData(query.data) ?? [];
  const [editing, setEditing] = useState<Draft | null>(null);

  const open = (p?: StorefrontPageAdminDto) =>
    setEditing(
      p
        ? {
            id: p.id, slug: p.slug, title: p.title, seoTitle: p.seoTitle ?? '', seoDescription: p.seoDescription ?? '', isPublished: p.isPublished, isSystemPage: p.isSystemPage,
            blocks: p.blocks.map((b) => ({ key: b.id, id: b.id, type: b.type, title: b.title, subtitle: b.subtitle, settingsJson: b.settingsJson, isVisible: b.isVisible })),
          }
        : { id: null, slug: pages.some((x) => x.slug === 'home') ? '' : 'home', title: '', seoTitle: '', seoDescription: '', isPublished: true, isSystemPage: false, blocks: [] },
    );

  return (
    <PageContainer>
      <PageHeader title={t('sections.pages')} onBack={() => router.push('/loja')} actions={<Button variant="contained" startIcon={<AddIcon />} onClick={() => open()}>{t('pages.new')}</Button>} />
      <ResponsiveList
        rows={pages}
        getRowId={(r) => r.id}
        loading={query.isLoading}
        error={query.isError}
        onRetry={() => query.refetch()}
        onRowClick={(r) => open(r)}
        empty={<EmptyState title={t('pages.empty')} description={t('pages.emptyHint')} action={<Button variant="contained" onClick={() => open()}>{t('pages.new')}</Button>} />}
        columns={[
          { field: 'title', headerName: t('pages.title'), flex: 2, mobile: 'title' },
          { field: 'slug', headerName: t('pages.slug'), flex: 1.2, mobile: 'subtitle', render: (r) => `/${r.slug === 'home' ? '' : r.slug}` },
          { field: 'blocks', headerName: t('pages.blocks'), flex: 0.6, mobile: 'meta', render: (r) => String(r.blocks.length) },
          { field: 'isPublished', headerName: '', flex: 0.8, mobile: 'meta', render: (r) => <StatusChip label={r.isPublished ? t('pages.published') : t('inactive')} tone={r.isPublished ? 'success' : 'neutral'} /> },
        ]}
      />
      {editing && <PageDialog draft={editing} onClose={() => setEditing(null)} />}
    </PageContainer>
  );
}

function PageDialog({ draft, onClose }: { draft: Draft; onClose: () => void }) {
  const t = useTranslations('storeAdmin');
  const queryClient = useQueryClient();
  const [d, setD] = useState<Draft>(draft);
  const [failure, setFailure] = useState<string | null>(null);
  const set = (patch: Partial<Draft>) => setD((x) => ({ ...x, ...patch }));
  const setBlock = (key: string, patch: Partial<BlockInput>) => set({ blocks: d.blocks.map((b) => (b.key === key ? { ...b, ...patch } : b)) });
  const move = (index: number, delta: number) => {
    const blocks = [...d.blocks];
    const [item] = blocks.splice(index, 1);
    blocks.splice(index + delta, 0, item!);
    set({ blocks });
  };
  const invalidBlock = d.blocks.some((b) => !isJsonObject(b.settingsJson));
  const canSave = isSlug(d.slug) && d.title.trim().length > 0 && !invalidBlock;

  const done = async () => {
    await queryClient.invalidateQueries({ queryKey: getListStorefrontPagesQueryKey() });
    onClose();
  };

  const save = async () => {
    setFailure(null);
    const body = {
      slug: d.slug,
      title: d.title.trim(),
      seoTitle: d.seoTitle || null,
      seoDescription: d.seoDescription || null,
      isPublished: d.isPublished,
      blocks: d.blocks.map(({ key: _key, ...b }) => ({ ...b, settingsJson: b.settingsJson || '{}' })),
    };
    try {
      if (d.id) await updateStorefrontPage(d.id, body);
      else await createStorefrontPage(body);
      await done();
    } catch (e) {
      setFailure(apiMessage(e, t('saveError')));
    }
  };

  const remove = async () => {
    if (!d.id || !window.confirm(t('confirmDelete', { name: d.title }))) return;
    try {
      await deleteStorefrontPage(d.id);
      await done();
    } catch (e) {
      setFailure(apiMessage(e, t('saveError')));
    }
  };

  return (
    <ResponsiveDialog
      open
      title={d.id ? d.title : t('pages.new')}
      onClose={onClose}
      actions={
        <>
          {d.id && !d.isSystemPage && <Button color="error" onClick={remove} sx={{ mr: 'auto' }}>{t('delete')}</Button>}
          <Button onClick={onClose}>{t('cancel')}</Button>
          <Button variant="contained" onClick={save} disabled={!canSave}>{t('save')}</Button>
        </>
      }
    >
      <Stack spacing={2} sx={{ pt: 1, minWidth: { sm: 560 } }}>
        <TextField label={t('pages.title')} value={d.title} onChange={(e) => set({ title: e.target.value })} required />
        <TextField
          label={t('pages.slug')}
          value={d.slug}
          onChange={(e) => set({ slug: e.target.value.toLowerCase().replace(/\s+/g, '-') })}
          error={d.slug.length > 0 && !isSlug(d.slug)}
          helperText={t('pages.slugHint')}
          disabled={d.isSystemPage}
          inputProps={{ autoCapitalize: 'none', spellCheck: false }}
        />
        <TextField label={t('settings.seoTitle')} value={d.seoTitle} onChange={(e) => set({ seoTitle: e.target.value })} inputProps={{ maxLength: 70 }} />
        <TextField label={t('settings.seoDescription')} value={d.seoDescription} onChange={(e) => set({ seoDescription: e.target.value })} inputProps={{ maxLength: 160 }} multiline minRows={2} />
        <FormControlLabel control={<Switch checked={d.isPublished} onChange={(e) => set({ isPublished: e.target.checked })} />} label={t('pages.published')} />

        <Typography variant="subtitle1">{t('pages.blocks')}</Typography>
        {d.blocks.map((b, i) => (
          <Card key={b.key} variant="outlined">
            <CardContent>
              <Stack spacing={1.5}>
                <Stack direction="row" spacing={1} sx={{ alignItems: 'center' }}>
                  <TextField select size="small" label={t('pages.blockType')} value={b.type} onChange={(e) => setBlock(b.key, { type: e.target.value })} sx={{ flex: 1 }}>
                    {BLOCK_TYPES.map((type) => <MenuItem key={type} value={type}>{t(`pages.blockTypes.${type}`)}</MenuItem>)}
                  </TextField>
                  <IconButton aria-label={t('moveUp')} disabled={i === 0} onClick={() => move(i, -1)}><ArrowUpwardIcon fontSize="small" /></IconButton>
                  <IconButton aria-label={t('moveDown')} disabled={i === d.blocks.length - 1} onClick={() => move(i, 1)}><ArrowDownwardIcon fontSize="small" /></IconButton>
                  <IconButton aria-label={t('delete')} onClick={() => set({ blocks: d.blocks.filter((x) => x.key !== b.key) })}><DeleteOutlineIcon fontSize="small" /></IconButton>
                </Stack>
                <TextField size="small" label={t('pages.blockTitle')} value={b.title ?? ''} onChange={(e) => setBlock(b.key, { title: e.target.value || null })} />
                <TextField size="small" label={t('pages.blockSubtitle')} value={b.subtitle ?? ''} onChange={(e) => setBlock(b.key, { subtitle: e.target.value || null })} />
                <TextField
                  size="small"
                  label={t('pages.blockSettings')}
                  value={b.settingsJson}
                  onChange={(e) => setBlock(b.key, { settingsJson: e.target.value })}
                  error={!isJsonObject(b.settingsJson)}
                  helperText={!isJsonObject(b.settingsJson) ? t('pages.blockSettingsInvalid') : undefined}
                  multiline
                  minRows={1}
                  slotProps={{ htmlInput: { spellCheck: false, style: { fontFamily: 'monospace' } } }}
                />
                <FormControlLabel control={<Switch size="small" checked={b.isVisible} onChange={(e) => setBlock(b.key, { isVisible: e.target.checked })} />} label={t('pages.visible')} />
              </Stack>
            </CardContent>
          </Card>
        ))}
        <Button startIcon={<AddIcon />} onClick={() => set({ blocks: [...d.blocks, { key: newKey(), id: null, type: 'FeaturedProducts', title: null, subtitle: null, settingsJson: '{}', isVisible: true }] })}>
          {t('pages.addBlock')}
        </Button>
        {failure && <Alert severity="error">{failure}</Alert>}
      </Stack>
    </ResponsiveDialog>
  );
}
