'use client';

import Card from '@mui/material/Card';
import CardContent from '@mui/material/CardContent';
import Chip from '@mui/material/Chip';
import Divider from '@mui/material/Divider';
import Grid from '@mui/material/Grid';
import Stack from '@mui/material/Stack';
import Typography from '@mui/material/Typography';
import { okData, useGetPlatformCatalog, useSearchSegments } from '@orbe/api-client';
import { EmptyState, ErrorState, LoadingSkeleton, PageContainer, PageHeader, SearchField, StatusChip } from '@orbe/ui';
import { useRouter } from 'next/navigation';
import { useState } from 'react';
import { ConsoleShell } from '../ConsoleShell';
import { MODULE_NAMES } from '@/features/console/metrics';

const TERM_LABELS: Record<string, string> = {
  customer: 'Cliente',
  customers: 'Clientes',
  asset: 'Ativo do cliente',
  assets: 'Ativos do cliente',
  professional: 'Profissional',
  professionals: 'Profissionais',
  appointment: 'Agendamento',
  appointments: 'Agendamentos',
  serviceOrder: 'Ordem de serviço',
  serviceOrders: 'Ordens de serviço',
  product: 'Produto',
  products: 'Produtos',
};

export default function ConsolePerfisPage() {
  const router = useRouter();
  const [segmentQuery, setSegmentQuery] = useState('');
  const [selectedProfile, setSelectedProfile] = useState<string>('');

  const catalogQuery = useGetPlatformCatalog();
  const segmentsQuery = useSearchSegments({ q: segmentQuery || undefined });

  const catalog = okData(catalogQuery.data);
  const profiles = catalog?.profiles ?? [];
  const segments = okData(segmentsQuery.data) ?? [];

  const filteredProfiles = selectedProfile ? profiles.filter((p) => p.code === selectedProfile) : profiles;

  return (
    <ConsoleShell>
      <PageContainer>
        <PageHeader
          title="Perfis de negócio e segmentos"
          subtitle="12 perfis com presets de módulos e terminologia cobrindo ~200 segmentos (docs/01)"
          onBack={() => router.push('/')}
        />

        <Card variant="outlined" sx={{ mb: 3 }}>
          <CardContent>
            <Stack spacing={2}>
              <div>
                <Typography variant="subtitle1">Simulador de busca de segmento (onboarding)</Typography>
                <Typography variant="body2" color="text.secondary">
                  Experimente buscar sem acento (ex.: &ldquo;pizza&rdquo;, &ldquo;acai&rdquo;, &ldquo;oficina&rdquo;, &ldquo;barbearia&rdquo;, &ldquo;pet&rdquo;) para ver qual perfil de negócio é aplicado.
                </Typography>
              </div>
              <SearchField value={segmentQuery} onChange={setSegmentQuery} placeholder="Buscar segmento (ex.: pizzaria, autopeças, clínica)…" />
              {segments.length > 0 ? (
                <Stack direction="row" spacing={1} sx={{ flexWrap: 'wrap', gap: 1 }}>
                  {segments.map((seg) => (
                    <Chip
                      key={`${seg.profileCode}:${seg.name}`}
                      label={`${seg.name} → ${seg.profileName}`}
                      color={selectedProfile === seg.profileCode ? 'primary' : 'default'}
                      variant={selectedProfile === seg.profileCode ? 'filled' : 'outlined'}
                      onClick={() => setSelectedProfile((cur) => (cur === seg.profileCode ? '' : seg.profileCode))}
                    />
                  ))}
                </Stack>
              ) : (
                !segmentsQuery.isLoading && <EmptyState title="Nenhum segmento encontrado" description="Tente outro termo de busca." />
              )}
            </Stack>
          </CardContent>
        </Card>

        {selectedProfile && (
          <Stack direction="row" spacing={1} sx={{ alignItems: 'center', mb: 2 }}>
            <Typography variant="body2" color="text.secondary">
              Filtrando pelo perfil:
            </Typography>
            <Chip label={profiles.find((p) => p.code === selectedProfile)?.name ?? selectedProfile} onDelete={() => setSelectedProfile('')} color="primary" size="small" />
          </Stack>
        )}

        {catalogQuery.isLoading ? (
          <LoadingSkeleton variant="cards" rows={4} />
        ) : catalogQuery.isError ? (
          <ErrorState onRetry={() => catalogQuery.refetch()} />
        ) : (
          <Grid container spacing={2}>
            {filteredProfiles.map((profile) => {
              const terms = Object.entries(profile.terminology ?? {});
              return (
                <Grid key={profile.code} size={{ xs: 12, sm: 6, md: 4 }}>
                  <Card sx={{ height: '100%' }}>
                    <CardContent>
                      <Stack spacing={1.5}>
                        <Stack direction="row" sx={{ justifyContent: 'space-between', alignItems: 'flex-start' }}>
                          <Typography variant="h6">{profile.name}</Typography>
                          <Chip size="small" label={profile.code} variant="outlined" />
                        </Stack>
                        <Typography variant="body2" color="text.secondary">
                          {profile.description}
                        </Typography>

                        <Divider />

                        <div>
                          <Typography variant="caption" color="text.secondary" sx={{ display: 'block', mb: 0.5 }}>
                            Módulos ativados no onboarding:
                          </Typography>
                          <Stack direction="row" spacing={0.5} sx={{ flexWrap: 'wrap', gap: 0.5 }}>
                            {profile.defaultModules.map((mod) => (
                              <StatusChip key={mod} label={MODULE_NAMES[mod] ?? mod} tone="info" />
                            ))}
                          </Stack>
                        </div>

                        <div>
                          <Typography variant="caption" color="text.secondary" sx={{ display: 'block', mb: 0.5 }}>
                            Terminologia do perfil:
                          </Typography>
                          {terms.length === 0 ? (
                            <Typography variant="body2" color="text.secondary">
                              Padrão (Cliente, Produto, Agendamento)
                            </Typography>
                          ) : (
                            <Stack direction="row" spacing={0.5} sx={{ flexWrap: 'wrap', gap: 0.5 }}>
                              {terms.map(([k, v]) => (
                                <Chip key={k} size="small" label={`${TERM_LABELS[k] ?? k}: ${v}`} variant="outlined" />
                              ))}
                            </Stack>
                          )}
                        </div>
                      </Stack>
                    </CardContent>
                  </Card>
                </Grid>
              );
            })}
          </Grid>
        )}
      </PageContainer>
    </ConsoleShell>
  );
}
