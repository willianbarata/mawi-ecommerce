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
import { ApiError, okData, updateOrgSettings, useGetOrgSettings } from '@mawi/api-client';
import { DEFAULT_BRAND, LoadingSkeleton, MawiThemePreview, PageContainer, PageHeader, StatCard, StickyActionBar, StatusChip, contrastRatio, bestTextColor, ensureAccessible } from '@mawi/ui';
import { useTranslations } from 'next-intl';
import { useRouter } from 'next/navigation';
import { useEffect, useState } from 'react';
import { BrandImageField } from '@/features/branding/BrandImageField';

const FONTS = ['Inter', 'Poppins', 'Nunito', 'Montserrat', 'Roboto'] as const;
type Font = (typeof FONTS)[number];

/** Aparência white label com pré-visualização ao vivo e checagem de contraste WCAG (docs/50 §3.1). */
export default function AparenciaPage() {
  const router = useRouter();
  const query = useGetOrgSettings();
  const settings = okData(query.data);
  const [primary, setPrimary] = useState(DEFAULT_BRAND.primary);
  const [secondary, setSecondary] = useState(DEFAULT_BRAND.secondary ?? DEFAULT_BRAND.primary);
  const [font, setFont] = useState<Font>('Inter');
  const [radius, setRadius] = useState<0 | 8 | 16>(8);
  const t = useTranslations('storeAdmin.brandImage');
  const [logoUrl, setLogoUrl] = useState('');
  const [error, setError] = useState<string | null>(null);
  const [saved, setSaved] = useState(false);

  useEffect(() => {
    if (!settings) return;
    setPrimary(settings.primaryColor);
    setSecondary(settings.secondaryColor);
    setFont(settings.fontFamily as Font);
    setRadius(settings.radius as 0 | 8 | 16);
    setLogoUrl(settings.logoUrl ?? '');
  }, [settings]);

  const ratio = /^#[0-9a-f]{6}$/i.test(primary) ? contrastRatio(primary, bestTextColor(primary)) : 0;
  const accessible = ratio >= 4.5;

  const save = async () => {
    setError(null);
    try {
      await updateOrgSettings({ primaryColor: primary, secondaryColor: secondary, fontFamily: font, radius, logoUrl: logoUrl || null, terminology: settings?.terminology ?? null });
      setSaved(true);
      router.refresh(); // tema do servidor é refeito com a nova marca
    } catch (e) {
      setError(e instanceof ApiError ? e.message : 'Não foi possível salvar.');
    }
  };

  if (query.isLoading) return <PageContainer><LoadingSkeleton /></PageContainer>;

  return (
    <PageContainer>
      <PageHeader title="Aparência" subtitle="Painel, loja, cardápio e mensagens usam esta identidade." onBack={() => router.push('/configuracoes')} />
      <Grid container spacing={3}>
        <Grid size={{ xs: 12, md: 6 }}>
          <Stack spacing={2}>
            <BrandImageField label={t('logo')} hint={t('hint')} value={logoUrl} onChange={(url) => setLogoUrl(url ?? '')} />
            <Stack direction="row" spacing={2}>
              <TextField label="Cor principal" type="color" value={primary} onChange={(e) => setPrimary(e.target.value)} sx={{ flex: 1 }} />
              <TextField label="Cor secundária" type="color" value={secondary} onChange={(e) => setSecondary(e.target.value)} sx={{ flex: 1 }} />
            </Stack>
            {!accessible && (
              <Alert
                severity="warning"
                action={<Button color="inherit" size="small" onClick={() => setPrimary(ensureAccessible(primary))}>Ajustar</Button>}
              >
                Contraste baixo ({ratio.toFixed(1)}:1). Textos sobre esta cor ficam difíceis de ler.
              </Alert>
            )}
            <TextField select label="Fonte" value={font} onChange={(e) => setFont(e.target.value as Font)}>
              {FONTS.map((f) => <MenuItem key={f} value={f}>{f}</MenuItem>)}
            </TextField>
            <Box>
              <Typography variant="body2" color="text.secondary" gutterBottom>Cantos</Typography>
              <ToggleButtonGroup exclusive value={radius} onChange={(_, v) => v !== null && setRadius(v)}>
                <ToggleButton value={0}>Retos</ToggleButton>
                <ToggleButton value={8}>Suaves</ToggleButton>
                <ToggleButton value={16}>Arredondados</ToggleButton>
              </ToggleButtonGroup>
            </Box>
            {error && <Alert severity="error">{error}</Alert>}
          </Stack>
        </Grid>
        <Grid size={{ xs: 12, md: 6 }}>
          <Typography variant="overline" color="text.secondary">Pré-visualização</Typography>
          <MawiThemePreview brand={{ primary, secondary, fontFamily: font, radius }}>
            <Card>
              <CardContent>
                <Stack spacing={2}>
                  <Typography variant="h6">Pedido #1234</Typography>
                  <Stack direction="row" spacing={1}>
                    <StatusChip label="Pago" tone="success" />
                    <StatusChip label="Em preparo" tone="progress" />
                  </Stack>
                  <StatCard label="Vendas hoje" value="R$ 3.250,40" delta={12.5} />
                  <Stack direction="row" spacing={1}>
                    <Button variant="contained">Confirmar</Button>
                    <Button variant="outlined" color="secondary">Detalhes</Button>
                  </Stack>
                </Stack>
              </CardContent>
            </Card>
          </MawiThemePreview>
        </Grid>
      </Grid>
      <StickyActionBar>
        <Button variant="contained" onClick={save}>Salvar</Button>
      </StickyActionBar>
      <Snackbar open={saved} autoHideDuration={3000} onClose={() => setSaved(false)} message="Aparência salva." />
    </PageContainer>
  );
}
