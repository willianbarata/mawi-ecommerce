'use client';

import Grid from '@mui/material/Grid';
import { PageContainer, PageHeader, StatCard } from '@orbe/ui';
import { formatMoney } from '@orbe/utils';

/** Console do super admin (docs/20 §20.1). Tenants, planos, perfis e métricas chegam na F1. */
export default function ConsoleHome() {
  return (
    <PageContainer>
      <PageHeader title="Console da plataforma" subtitle="Visão geral" />
      <Grid container spacing={2}>
        <Grid size={{ xs: 12, sm: 6, md: 3 }}><StatCard label="MRR" value={formatMoney(0)} /></Grid>
        <Grid size={{ xs: 12, sm: 6, md: 3 }}><StatCard label="Tenants ativos" value="0" /></Grid>
        <Grid size={{ xs: 12, sm: 6, md: 3 }}><StatCard label="Em trial" value="0" /></Grid>
        <Grid size={{ xs: 12, sm: 6, md: 3 }}><StatCard label="Churn (30 dias)" value="0%" /></Grid>
      </Grid>
    </PageContainer>
  );
}
