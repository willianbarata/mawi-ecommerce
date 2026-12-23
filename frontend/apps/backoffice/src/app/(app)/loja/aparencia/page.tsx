'use client';

import Alert from '@mui/material/Alert';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Card from '@mui/material/Card';
import CardContent from '@mui/material/CardContent';
import Grid from '@mui/material/Grid';
import MenuItem from '@mui/material/MenuItem';
import Snackbar from '@mui/material/Snackbar';
import Stack from '@mui/material/Stack';
import TextField from '@mui/material/TextField';
import ToggleButton from '@mui/material/ToggleButton';
import ToggleButtonGroup from '@mui/material/ToggleButtonGroup';
import Typography from '@mui/material/Typography';
import { common, grey } from '@mui/material/colors';
import ComputerIcon from '@mui/icons-material/Computer';
import SearchIcon from '@mui/icons-material/Search';
import ShoppingBagOutlinedIcon from '@mui/icons-material/ShoppingBagOutlined';
import SmartphoneIcon from '@mui/icons-material/Smartphone';
import { ApiError, getStorefrontTheme, saveStorefrontTheme, type SaveStorefrontThemeRequest } from '@mawi/api-client';
import { DEFAULT_BRAND, LoadingSkeleton, MawiThemePreview, PageContainer, PageHeader, StickyActionBar, bestTextColor, contrastRatio, ensureAccessible } from '@mawi/ui';
import { formatMoney } from '@mawi/utils';
import { useTranslations } from 'next-intl';
import { useRouter } from 'next/navigation';
import { useEffect, useState } from 'react';
import { BrandImageField } from '@/features/branding/BrandImageField';
import { ImagePalette } from '@/features/storefront/ImagePalette';
import { apiMessage, useStore } from '@/features/storefront/store';

const FONTS = ['Inter', 'Poppins', 'Nunito', 'Montserrat', 'Roboto'] as const;
const RADII = [{ value: '0px', key: 'cornersSquare' }, { value: '8px', key: 'cornersSoft' }, { value: '16px', key: 'cornersRound' }] as const;
const CARDS = [{ value: 'flat', key: 'cardFlat' }, { value: 'outlined', key: 'cardOutlined' }, { value: 'elevated', key: 'cardElevated' }] as const;

const HEX = /^#[0-9a-f]{6}$/i;
/** "#fff" → "#FFFFFF" (o seletor de cor do navegador só aceita 6 dígitos). */
const hex6 = (c: string) => (/^#[0-9a-f]{3}$/i.test(c) ? `#${[...c.slice(1)].map((x) => x + x).join('')}` : c).toUpperCase();

// Padrões vindos dos tokens do design system (sem cores fixas no componente).
const DEFAULT: SaveStorefrontThemeRequest = {
  preset: 'Modern', primaryColor: hex6(DEFAULT_BRAND.primary), secondaryColor: hex6(DEFAULT_BRAND.secondary ?? DEFAULT_BRAND.primary), accentColor: hex6(DEFAULT_BRAND.secondary ?? DEFAULT_BRAND.primary),
  backgroundColor: hex6(common.white), textColor: hex6(grey[900]), fontFamily: 'Inter', borderRadius: '8px', cardStyle: 'flat', logoUrl: null, faviconUrl: null, customCss: null,
};

const radiusOf = (r: string): 0 | 8 | 16 => { const px = Number.parseInt(r, 10); return Number.isNaN(px) ? 8 : px <= 2 ? 0 : px >= 12 ? 16 : 8; };
const fontOf = (f: string) => FONTS.find((x) => f.toLowerCase().includes(x.toLowerCase())) ?? 'Inter';

/** Aparência da loja (F4-FE-09): cores, fonte, cantos, cartões e logo, com pré-visualização no celular e no computador. */
export default function LojaAparenciaPage() {
  const t = useTranslations('storeAdmin');
  const router = useRouter();
  const { store, loading: storeLoading } = useStore();
  const [theme, setTheme] = useState<SaveStorefrontThemeRequest>(DEFAULT);
  const [loading, setLoading] = useState(true);
  const [device, setDevice] = useState<'mobile' | 'desktop'>('mobile');
  const [failure, setFailure] = useState<string | null>(null);
  const [saved, setSaved] = useState(false);
  const [saving, setSaving] = useState(false);

  useEffect(() => {
    if (store === null) router.replace('/loja/dados');
  }, [store, router]);

  useEffect(() => {
    if (!store) return;
    let alive = true;
    getStorefrontTheme()
      .then((res) => {
        const data = res.status === 200 ? res.data : null;
        if (alive && data) setTheme({ ...data });
      })
      .catch((e: unknown) => {
        // Loja sem tema salvo ainda: fica o padrão.
        if (!(e instanceof ApiError && e.status === 404)) setFailure(apiMessage(e, t('saveError')));
      })
      .finally(() => alive && setLoading(false));
    return () => {
      alive = false;
    };
  }, [store, t]);

  if (storeLoading || loading) return <PageContainer><LoadingSkeleton /></PageContainer>;

  const set = (patch: Partial<SaveStorefrontThemeRequest>) => setTheme((x) => ({ ...x, ...patch }));
  const ratio = HEX.test(theme.primaryColor) ? contrastRatio(theme.primaryColor, bestTextColor(theme.primaryColor)) : 0;
  const textRatio = HEX.test(theme.textColor) && HEX.test(theme.backgroundColor) ? contrastRatio(theme.textColor, theme.backgroundColor) : 0;
  const valid = [theme.primaryColor, theme.secondaryColor, theme.accentColor, theme.backgroundColor, theme.textColor].every((c) => HEX.test(c));

  const save = async () => {
    setSaving(true);
    setFailure(null);
    try {
      await saveStorefrontTheme({ ...theme, logoUrl: theme.logoUrl || null, faviconUrl: theme.faviconUrl || null });
      setSaved(true);
    } catch (e) {
      setFailure(apiMessage(e, t('saveError')));
    } finally {
      setSaving(false);
    }
  };

  const color = (field: 'primaryColor' | 'secondaryColor' | 'accentColor' | 'backgroundColor' | 'textColor', label: string) => (
    <TextField label={label} type="color" value={HEX.test(theme[field]) ? theme[field] : DEFAULT[field]} onChange={(e) => set({ [field]: e.target.value.toUpperCase() })} sx={{ flex: 1, minWidth: 96 }} />
  );

  return (
    <PageContainer>
      <PageHeader title={t('sections.theme')} onBack={() => router.push('/loja')} />
      <Grid container spacing={3}>
        <Grid size={{ xs: 12, md: 5 }}>
          <Stack spacing={2.5}>
            <Typography variant="subtitle1">{t('theme.colors')}</Typography>
            <ImagePalette
              onApply={(p) => set({ primaryColor: hex6(p.primary), secondaryColor: hex6(p.secondary), accentColor: hex6(p.accent), backgroundColor: hex6(p.background), textColor: hex6(p.text) })}
            />
            <Stack direction="row" spacing={2} useFlexGap sx={{ flexWrap: 'wrap' }}>
              {color('primaryColor', t('theme.primary'))}
              {color('secondaryColor', t('theme.secondary'))}
              {color('accentColor', t('theme.accent'))}
            </Stack>
            <Stack direction="row" spacing={2}>
              {color('backgroundColor', t('theme.background'))}
              {color('textColor', t('theme.text'))}
            </Stack>
            {ratio > 0 && ratio < 4.5 && (
              <Alert severity="warning" action={<Button color="inherit" size="small" onClick={() => set({ primaryColor: ensureAccessible(theme.primaryColor).toUpperCase() })}>{t('theme.fix')}</Button>}>
                {t('theme.lowContrast', { ratio: ratio.toFixed(1) })}
              </Alert>
            )}
            {textRatio > 0 && textRatio < 4.5 && <Alert severity="warning">{t('theme.lowContrast', { ratio: textRatio.toFixed(1) })}</Alert>}
            <TextField select label={t('theme.font')} value={fontOf(theme.fontFamily)} onChange={(e) => set({ fontFamily: e.target.value })}>
              {FONTS.map((f) => <MenuItem key={f} value={f} sx={{ fontFamily: f }}>{f}</MenuItem>)}
            </TextField>
            <Box>
              <Typography variant="body2" color="text.secondary" gutterBottom>{t('theme.corners')}</Typography>
              <ToggleButtonGroup exclusive value={`${radiusOf(theme.borderRadius)}px`} onChange={(_, v: string | null) => v && set({ borderRadius: v })}>
                {RADII.map((r) => <ToggleButton key={r.value} value={r.value}>{t(`theme.${r.key}`)}</ToggleButton>)}
              </ToggleButtonGroup>
            </Box>
            <Box>
              <Typography variant="body2" color="text.secondary" gutterBottom>{t('theme.cardStyle')}</Typography>
              <ToggleButtonGroup exclusive value={theme.cardStyle} onChange={(_, v: string | null) => v && set({ cardStyle: v })}>
                {CARDS.map((c) => <ToggleButton key={c.value} value={c.value}>{t(`theme.${c.key}`)}</ToggleButton>)}
              </ToggleButtonGroup>
            </Box>
            <BrandImageField label={t('brandImage.logo')} hint={t('brandImage.hint')} value={theme.logoUrl} onChange={(logoUrl) => set({ logoUrl })} />
            <BrandImageField label={t('brandImage.favicon')} hint={t('brandImage.faviconHint')} size="thumb" value={theme.faviconUrl} onChange={(faviconUrl) => set({ faviconUrl })} />
            {failure && <Alert severity="error">{failure}</Alert>}
          </Stack>
        </Grid>

        <Grid size={{ xs: 12, md: 7 }}>
          <Stack direction="row" sx={{ alignItems: 'center', mb: 1 }}>
            <Typography variant="overline" color="text.secondary" sx={{ flex: 1 }}>{t('theme.preview')}</Typography>
            <ToggleButtonGroup size="small" exclusive value={device} onChange={(_, v: 'mobile' | 'desktop' | null) => v && setDevice(v)}>
              <ToggleButton value="mobile" aria-label={t('theme.mobile')}><SmartphoneIcon fontSize="small" /></ToggleButton>
              <ToggleButton value="desktop" aria-label={t('theme.desktop')}><ComputerIcon fontSize="small" /></ToggleButton>
            </ToggleButtonGroup>
          </Stack>
          <StorePreview theme={theme} name={store?.name ?? ''} device={device} />
        </Grid>
      </Grid>
      <StickyActionBar>
        <Button variant="contained" onClick={save} disabled={!valid || saving}>{t('save')}</Button>
      </StickyActionBar>
      <Snackbar open={saved} autoHideDuration={3000} onClose={() => setSaved(false)} message={t('saved')} />
    </PageContainer>
  );
}

/** Miniatura da loja com o tema escolhido (mesma conversão de marca usada pela loja). */
function StorePreview({ theme, name, device }: { theme: SaveStorefrontThemeRequest; name: string; device: 'mobile' | 'desktop' }) {
  const t = useTranslations('storeAdmin');
  const mobile = device === 'mobile';
  const brand = { primary: HEX.test(theme.primaryColor) ? theme.primaryColor : DEFAULT.primaryColor, secondary: HEX.test(theme.secondaryColor) ? theme.secondaryColor : DEFAULT.secondaryColor, fontFamily: fontOf(theme.fontFamily), radius: radiusOf(theme.borderRadius) };
  const cardSx = theme.cardStyle === 'outlined' ? { border: 1, borderColor: 'divider', boxShadow: 'none' } : theme.cardStyle === 'elevated' ? { boxShadow: 4 } : { boxShadow: 'none' };

  return (
    <Box sx={{ mx: 'auto', width: mobile ? 360 : '100%', maxWidth: '100%', border: 8, borderColor: 'grey.900', borderRadius: mobile ? 5 : 2, overflow: 'hidden', transition: 'width .2s' }}>
      <MawiThemePreview brand={brand}>
        <Box sx={{ bgcolor: theme.backgroundColor, color: theme.textColor, minHeight: 420, fontFamily: brand.fontFamily }}>
          <Box sx={{ bgcolor: 'secondary.main', color: 'secondary.contrastText', textAlign: 'center', py: 0.5, fontSize: 12, fontWeight: 600 }}>{t('banners.positions.TopBar')}</Box>
          <Stack direction="row" spacing={1.5} sx={{ bgcolor: 'primary.main', color: 'primary.contrastText', px: 2, py: 1.5, alignItems: 'center' }}>
            {theme.logoUrl && <Box component="img" src={theme.logoUrl} alt="" sx={{ height: 28, maxWidth: 90, objectFit: 'contain' }} />}
            <Typography fontWeight={700} noWrap sx={{ flex: mobile ? 1 : 'none' }}>{name}</Typography>
            {!mobile && (
              <Stack direction="row" spacing={1} sx={{ flex: 1, bgcolor: 'background.paper', color: 'text.secondary', borderRadius: 1, px: 1.5, py: 0.5, alignItems: 'center' }}>
                <SearchIcon fontSize="small" />
                <Typography variant="body2">{t('theme.sampleSearch')}</Typography>
              </Stack>
            )}
            <ShoppingBagOutlinedIcon />
          </Stack>
          <Box sx={{ p: 2 }}>
            <Typography variant="h6" fontWeight={700} sx={{ mb: 1.5, color: theme.textColor }}>{t('theme.sampleCategory')}</Typography>
            <Box sx={{ display: 'grid', gap: 1.5, gridTemplateColumns: mobile ? '1fr 1fr' : 'repeat(4, 1fr)' }}>
              {[59.9, 89.9, 129.9, 39.9].slice(0, mobile ? 2 : 4).map((price, i) => (
                <Card key={i} sx={{ ...cardSx, borderRadius: `${brand.radius}px` }}>
                  <Box sx={{ aspectRatio: '1', bgcolor: 'action.hover' }} />
                  <CardContent sx={{ p: 1.5, '&:last-child': { pb: 1.5 } }}>
                    <Typography variant="body2" noWrap>{t('theme.sampleProduct')}</Typography>
                    <Typography fontWeight={800} sx={{ color: theme.accentColor }}>{formatMoney(price)}</Typography>
                  </CardContent>
                </Card>
              ))}
            </Box>
            <Button variant="contained" fullWidth sx={{ mt: 2 }}>{t('theme.sampleBuy')}</Button>
          </Box>
        </Box>
      </MawiThemePreview>
    </Box>
  );
}
