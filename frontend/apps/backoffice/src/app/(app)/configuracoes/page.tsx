'use client';

import Card from '@mui/material/Card';
import CardActionArea from '@mui/material/CardActionArea';
import CardContent from '@mui/material/CardContent';
import Grid from '@mui/material/Grid';
import Stack from '@mui/material/Stack';
import Typography from '@mui/material/Typography';
import ExtensionOutlinedIcon from '@mui/icons-material/ExtensionOutlined';
import PaletteOutlinedIcon from '@mui/icons-material/PaletteOutlined';
import PeopleOutlineIcon from '@mui/icons-material/PeopleOutline';
import PersonOutlineIcon from '@mui/icons-material/PersonOutline';
import StorefrontOutlinedIcon from '@mui/icons-material/StorefrontOutlined';
import { okData, useGetCurrentTenant } from '@orbe/api-client';
import { PageContainer, PageHeader, StatusChip } from '@orbe/ui';
import NextLink from 'next/link';
import type { ReactNode } from 'react';

const SECTIONS: { href: string; title: string; description: string; icon: ReactNode }[] = [
  { href: '/configuracoes/unidades', title: 'Empresa e unidades', description: 'Dados fiscais, endereço e horário de funcionamento.', icon: <StorefrontOutlinedIcon /> },
  { href: '/configuracoes/aparencia', title: 'Aparência', description: 'Logo, cores e fonte usadas no painel, loja e cardápio.', icon: <PaletteOutlinedIcon /> },
  { href: '/configuracoes/equipe', title: 'Equipe e permissões', description: 'Convide pessoas e defina o que cada uma pode fazer.', icon: <PeopleOutlineIcon /> },
  { href: '/configuracoes/modulos', title: 'Módulos e assinatura', description: 'Ative cardápio, agenda, PDV, OS e mais.', icon: <ExtensionOutlinedIcon /> },
  { href: '/configuracoes/minha-conta', title: 'Minha conta', description: 'Senha e PIN de operador.', icon: <PersonOutlineIcon /> },
];

const STATUS: Record<string, { label: string; tone: 'info' | 'success' | 'warning' | 'danger' | 'neutral' }> = {
  Trial: { label: 'Período de teste', tone: 'info' },
  Active: { label: 'Ativa', tone: 'success' },
  PastDue: { label: 'Pagamento pendente', tone: 'warning' },
  ReadOnly: { label: 'Somente leitura', tone: 'danger' },
  Suspended: { label: 'Suspensa', tone: 'danger' },
  Canceled: { label: 'Cancelada', tone: 'neutral' },
};

export default function ConfiguracoesPage() {
  const tenant = okData(useGetCurrentTenant().data);
  const status = tenant ? STATUS[tenant.status] : undefined;

  return (
    <PageContainer>
      <PageHeader title="Configurações" subtitle={tenant ? `${tenant.slug}.orbe.app` : undefined} actions={status && <StatusChip label={status.label} tone={status.tone} />} />
      <Grid container spacing={2}>
        {SECTIONS.map((s) => (
          <Grid key={s.href} size={{ xs: 12, sm: 6, md: 4 }}>
            <Card sx={{ height: '100%' }}>
              <CardActionArea component={NextLink} href={s.href} sx={{ height: '100%' }}>
                <CardContent>
                  <Stack direction="row" spacing={1.5} sx={{ alignItems: 'center', mb: 1, color: 'primary.main' }}>
                    {s.icon}
                    <Typography variant="subtitle1" color="text.primary">{s.title}</Typography>
                  </Stack>
                  <Typography variant="body2" color="text.secondary">{s.description}</Typography>
                </CardContent>
              </CardActionArea>
            </Card>
          </Grid>
        ))}
      </Grid>
    </PageContainer>
  );
}
