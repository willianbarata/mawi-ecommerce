'use client';

import Alert from '@mui/material/Alert';
import Button from '@mui/material/Button';
import Card from '@mui/material/Card';
import CardContent from '@mui/material/CardContent';
import Chip from '@mui/material/Chip';
import Grid from '@mui/material/Grid';
import Snackbar from '@mui/material/Snackbar';
import Stack from '@mui/material/Stack';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import RestartAltIcon from '@mui/icons-material/RestartAlt';
import {
  ApiError,
  getGetOrgSettingsQueryKey,
  okData,
  updateOrgSettings,
  useGetCurrentTenant,
  useGetOrgSettings,
} from '@orbe/api-client';
import { defaultTerminology, petShopOverrides, resolveTerminology, type BusinessProfileCode, type TermKey, type Terminology } from '@orbe/i18n';
import { LoadingSkeleton, PageContainer, PageHeader, StickyActionBar } from '@orbe/ui';
import { useQueryClient } from '@tanstack/react-query';
import { useRouter } from 'next/navigation';
import { useEffect, useState } from 'react';
import {
  TERMINOLOGY_GROUPS,
  buildTerminologyOverrides,
  getProfileBaseTerminology,
} from '@/features/settings/organizationConfig';

/**
 * Terminologia do negócio (docs/20 §20.3 e docs/01 §1 — F1-FE-07):
 * Permite ao tenant sobrescrever os termos exibidos nos menus, títulos e mensagens
 * (ex.: "Cliente" → "Paciente" ou "Tutor"; "Item do cliente" → "Pet" ou "Veículo").
 */
export default function TerminologiaPage() {
  const router = useRouter();
  const queryClient = useQueryClient();
  const settingsQuery = useGetOrgSettings();
  const tenantQuery = useGetCurrentTenant();

  const settings = okData(settingsQuery.data);
  const tenant = okData(tenantQuery.data);
  const profileCode = tenant?.profileCode as BusinessProfileCode | undefined;

  const [terms, setTerms] = useState<Terminology>(defaultTerminology);
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [saved, setSaved] = useState(false);

  useEffect(() => {
    if (!settings) return;
    setTerms(resolveTerminology(profileCode, settings.terminology as Partial<Terminology>));
  }, [settings, profileCode]);

  const setTerm = (key: TermKey, value: string) => {
    setTerms((prev) => ({ ...prev, [key]: value }));
  };

  const applyPreset = (overrides: Partial<Terminology>) => {
    const base = getProfileBaseTerminology(profileCode);
    setTerms({ ...base, ...overrides });
  };

  const resetToProfile = () => {
    setTerms(getProfileBaseTerminology(profileCode));
  };

  const save = async () => {
    if (!settings) return;
    setError(null);
    setSaving(true);
    try {
      const overrides = buildTerminologyOverrides(terms, profileCode);
      await updateOrgSettings({
        logoUrl: settings.logoUrl ?? null,
        primaryColor: settings.primaryColor,
        secondaryColor: settings.secondaryColor,
        fontFamily: settings.fontFamily,
        radius: settings.radius,
        terminology: overrides,
      });
      await queryClient.invalidateQueries({ queryKey: getGetOrgSettingsQueryKey() });
      setSaved(true);
      router.refresh();
    } catch (e) {
      setError(e instanceof ApiError ? e.message : 'Não foi possível salvar a terminologia.');
    } finally {
      setSaving(false);
    }
  };

  if (settingsQuery.isLoading) {
    return (
      <PageContainer>
        <LoadingSkeleton variant="cards" rows={4} />
      </PageContainer>
    );
  }

  return (
    <PageContainer>
      <PageHeader
        title="Terminologia"
        subtitle="Use as palavras do dia a dia do seu negócio em todas as telas do sistema"
        onBack={() => router.push('/configuracoes')}
        actions={
          <Button startIcon={<RestartAltIcon />} onClick={resetToProfile}>
            Restaurar padrão do perfil
          </Button>
        }
      />

      <Card variant="outlined" sx={{ mb: 3 }}>
        <CardContent>
          <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1.5} sx={{ justifyContent: 'space-between', alignItems: { sm: 'center' } }}>
            <div>
              <Typography variant="subtitle2">Sugestões rápidas por nicho</Typography>
              <Typography variant="body2" color="text.secondary">
                Aplique um conjunto de termos com um toque e personalize como preferir:
              </Typography>
            </div>
            <Stack direction="row" spacing={1} sx={{ flexWrap: 'wrap', gap: 1 }}>
              <Chip label="Pet shop (Tutor / Pet)" variant="outlined" onClick={() => applyPreset(petShopOverrides)} />
              <Chip
                label="Clínica / Saúde (Paciente / Consulta)"
                variant="outlined"
                onClick={() => applyPreset({ customer: 'Paciente', customers: 'Pacientes', appointment: 'Consulta', appointments: 'Consultas' })}
              />
              <Chip
                label="Oficina (Veículo / Técnico)"
                variant="outlined"
                onClick={() => applyPreset({ asset: 'Veículo', assets: 'Veículos', professional: 'Técnico', professionals: 'Técnicos' })}
              />
              <Chip
                label="Escola (Aluno / Aula)"
                variant="outlined"
                onClick={() => applyPreset({ customer: 'Aluno', customers: 'Alunos', professional: 'Professor', professionals: 'Professores', appointment: 'Aula', appointments: 'Aulas' })}
              />
            </Stack>
          </Stack>
        </CardContent>
      </Card>

      {error && (
        <Alert severity="error" sx={{ mb: 2 }}>
          {error}
        </Alert>
      )}

      <Grid container spacing={2}>
        {TERMINOLOGY_GROUPS.map((g) => (
          <Grid key={g.group} size={{ xs: 12, md: 6 }}>
            <Card sx={{ height: '100%' }}>
              <CardContent>
                <Stack spacing={2}>
                  <div>
                    <Typography variant="subtitle1">{g.group}</Typography>
                    <Typography variant="caption" color="text.secondary">
                      Exemplos: {g.examples}
                    </Typography>
                  </div>
                  <Grid container spacing={2}>
                    <Grid size={{ xs: 12, sm: 6 }}>
                      <TextField
                        label={g.singularLabel}
                        value={terms[g.singularKey] ?? ''}
                        onChange={(e) => setTerm(g.singularKey, e.target.value.slice(0, 40))}
                        fullWidth
                        required
                      />
                    </Grid>
                    <Grid size={{ xs: 12, sm: 6 }}>
                      <TextField
                        label={g.pluralLabel}
                        value={terms[g.pluralKey] ?? ''}
                        onChange={(e) => setTerm(g.pluralKey, e.target.value.slice(0, 40))}
                        fullWidth
                        required
                      />
                    </Grid>
                  </Grid>
                </Stack>
              </CardContent>
            </Card>
          </Grid>
        ))}
      </Grid>

      <StickyActionBar>
        <Button variant="outlined" onClick={resetToProfile}>
          Restaurar padrão
        </Button>
        <Button variant="contained" onClick={save} disabled={saving}>
          {saving ? 'Salvando…' : 'Salvar terminologia'}
        </Button>
      </StickyActionBar>

      <Snackbar open={saved} autoHideDuration={3000} onClose={() => setSaved(false)} message="Terminologia salva. Os menus foram atualizados." />
    </PageContainer>
  );
}
