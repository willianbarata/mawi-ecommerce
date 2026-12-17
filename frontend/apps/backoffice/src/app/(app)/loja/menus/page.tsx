'use client';

import Alert from '@mui/material/Alert';
import Button from '@mui/material/Button';
import Card from '@mui/material/Card';
import CardContent from '@mui/material/CardContent';
import IconButton from '@mui/material/IconButton';
import Snackbar from '@mui/material/Snackbar';
import Stack from '@mui/material/Stack';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import AddIcon from '@mui/icons-material/Add';
import ArrowDownwardIcon from '@mui/icons-material/ArrowDownward';
import ArrowUpwardIcon from '@mui/icons-material/ArrowUpward';
import DeleteOutlineIcon from '@mui/icons-material/DeleteOutline';
import { getListStorefrontMenusQueryKey, okData, saveStorefrontMenu, useListStorefrontMenus } from '@mawi/api-client';
import { LoadingSkeleton, PageContainer, PageHeader } from '@mawi/ui';
import { useQueryClient } from '@tanstack/react-query';
import { useTranslations } from 'next-intl';
import { useRouter } from 'next/navigation';
import { useEffect, useState } from 'react';
import { apiMessage, isMenuUrl } from '@/features/storefront/store';

const LOCATIONS = ['Header', 'Footer'] as const;
type Location = (typeof LOCATIONS)[number];
interface Link {
  key: string;
  label: string;
  url: string;
}

const newKey = () => Math.random().toString(36).slice(2);

function parse(json: string | undefined): Link[] {
  try {
    const raw: unknown = JSON.parse(json ?? '[]');
    return Array.isArray(raw)
      ? raw.filter((i): i is { label: string; url: string } => typeof i?.label === 'string' && typeof i?.url === 'string').map((i) => ({ key: newKey(), label: i.label, url: i.url }))
      : [];
  } catch {
    return [];
  }
}

/** Menus do topo e do rodapé da loja (F4-FE-10): links ordenáveis para categorias, páginas ou sites externos. */
export default function LojaMenusPage() {
  const t = useTranslations('storeAdmin');
  const router = useRouter();
  const query = useListStorefrontMenus();
  const [menus, setMenus] = useState<Record<Location, Link[]> | null>(null);

  useEffect(() => {
    const list = okData(query.data);
    if (!list || menus) return;
    setMenus({ Header: parse(list.find((m) => m.location === 'Header')?.itemsJson), Footer: parse(list.find((m) => m.location === 'Footer')?.itemsJson) });
  }, [query.data, menus]);

  if (query.isLoading || !menus) return <PageContainer><LoadingSkeleton /></PageContainer>;

  return (
    <PageContainer>
      <PageHeader title={t('sections.menus')} onBack={() => router.push('/loja')} />
      <Stack spacing={3} sx={{ maxWidth: 760 }}>
        {LOCATIONS.map((location) => (
          <MenuEditor key={location} location={location} links={menus[location]} onChange={(links) => setMenus((m) => (m ? { ...m, [location]: links } : m))} />
        ))}
      </Stack>
    </PageContainer>
  );
}

function MenuEditor({ location, links, onChange }: { location: Location; links: Link[]; onChange: (links: Link[]) => void }) {
  const t = useTranslations('storeAdmin');
  const queryClient = useQueryClient();
  const [failure, setFailure] = useState<string | null>(null);
  const [saved, setSaved] = useState(false);
  const update = (key: string, patch: Partial<Link>) => onChange(links.map((l) => (l.key === key ? { ...l, ...patch } : l)));
  const move = (index: number, delta: number) => {
    const next = [...links];
    const [item] = next.splice(index, 1);
    next.splice(index + delta, 0, item!);
    onChange(next);
  };
  const invalid = links.some((l) => !l.label.trim() || !isMenuUrl(l.url.trim()));

  const save = async () => {
    setFailure(null);
    try {
      await saveStorefrontMenu({ location, name: t(`menus.locations.${location}`), itemsJson: JSON.stringify(links.map((l) => ({ label: l.label.trim(), url: l.url.trim() }))) });
      await queryClient.invalidateQueries({ queryKey: getListStorefrontMenusQueryKey() });
      setSaved(true);
    } catch (e) {
      setFailure(apiMessage(e, t('saveError')));
    }
  };

  return (
    <Card variant="outlined">
      <CardContent>
        <Stack spacing={2}>
          <Typography variant="subtitle1">{t(`menus.locations.${location}`)}</Typography>
          {links.length === 0 && <Typography color="text.secondary">{t('menus.empty')}</Typography>}
          {links.map((l, i) => (
            <Stack key={l.key} direction={{ xs: 'column', sm: 'row' }} spacing={1} sx={{ alignItems: { sm: 'flex-start' } }}>
              <TextField size="small" label={t('menus.label')} value={l.label} onChange={(e) => update(l.key, { label: e.target.value })} sx={{ flex: 1 }} />
              <TextField
                size="small"
                label={t('menus.url')}
                value={l.url}
                onChange={(e) => update(l.key, { url: e.target.value })}
                error={l.url.length > 0 && !isMenuUrl(l.url.trim())}
                helperText={l.url.length > 0 && !isMenuUrl(l.url.trim()) ? t('menus.invalidUrl') : undefined}
                sx={{ flex: 1.4 }}
                inputProps={{ autoCapitalize: 'none', spellCheck: false }}
              />
              <Stack direction="row">
                <IconButton aria-label={t('moveUp')} disabled={i === 0} onClick={() => move(i, -1)}><ArrowUpwardIcon fontSize="small" /></IconButton>
                <IconButton aria-label={t('moveDown')} disabled={i === links.length - 1} onClick={() => move(i, 1)}><ArrowDownwardIcon fontSize="small" /></IconButton>
                <IconButton aria-label={t('delete')} onClick={() => onChange(links.filter((x) => x.key !== l.key))}><DeleteOutlineIcon fontSize="small" /></IconButton>
              </Stack>
            </Stack>
          ))}
          <Typography variant="caption" color="text.secondary">{t('menus.urlHint')}</Typography>
          <Stack direction="row" spacing={1}>
            <Button startIcon={<AddIcon />} onClick={() => onChange([...links, { key: newKey(), label: '', url: '/' }])}>{t('menus.addLink')}</Button>
            <Button variant="contained" onClick={save} disabled={invalid} sx={{ ml: 'auto' }}>{t('save')}</Button>
          </Stack>
          {failure && <Alert severity="error">{failure}</Alert>}
        </Stack>
      </CardContent>
      <Snackbar open={saved} autoHideDuration={3000} onClose={() => setSaved(false)} message={t('saved')} />
    </Card>
  );
}
