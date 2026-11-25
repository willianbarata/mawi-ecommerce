'use client';

import Alert from '@mui/material/Alert';
import Grid from '@mui/material/Grid';
import PaymentsOutlinedIcon from '@mui/icons-material/PaymentsOutlined';
import ReceiptLongOutlinedIcon from '@mui/icons-material/ReceiptLongOutlined';
import ShoppingBagOutlinedIcon from '@mui/icons-material/ShoppingBagOutlined';
import { PageContainer, PageHeader, StatCard } from '@orbe/ui';
import { formatMoney } from '@orbe/utils';
import { useTranslations } from 'next-intl';

/** Painel inicial (docs/20 §20.13). Os indicadores reais chegam com Vendas (F3) e Relatórios (F12). */
export default function InicioPage() {
  const t = useTranslations();
  return (
    <PageContainer>
      <PageHeader title={t('nav.home')} subtitle="Resumo do dia" />
      <Alert severity="info" sx={{ mb: 2 }}>
        Indicadores de exemplo. Os valores reais aparecem quando o módulo de Vendas estiver ativo.
      </Alert>
      <Grid container spacing={2}>
        <Grid size={{ xs: 12, sm: 6, md: 4 }}>
          <StatCard label="Vendas hoje" value={formatMoney(0)} icon={<PaymentsOutlinedIcon fontSize="small" />} hint="vs. ontem" delta={0} />
        </Grid>
        <Grid size={{ xs: 12, sm: 6, md: 4 }}>
          <StatCard label="Ticket médio" value={formatMoney(0)} icon={<ReceiptLongOutlinedIcon fontSize="small" />} />
        </Grid>
        <Grid size={{ xs: 12, sm: 6, md: 4 }}>
          <StatCard label="Pedidos em aberto" value="0" icon={<ShoppingBagOutlinedIcon fontSize="small" />} />
        </Grid>
      </Grid>
    </PageContainer>
  );
}
