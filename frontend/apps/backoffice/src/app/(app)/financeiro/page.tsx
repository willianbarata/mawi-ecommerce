'use client';

import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Card from '@mui/material/Card';
import CardContent from '@mui/material/CardContent';
import Stack from '@mui/material/Stack';
import Typography from '@mui/material/Typography';
import AccountBalanceWalletIcon from '@mui/icons-material/AccountBalanceWallet';
import ArrowDownwardIcon from '@mui/icons-material/ArrowDownward';
import ArrowUpwardIcon from '@mui/icons-material/ArrowUpward';
import ReceiptLongIcon from '@mui/icons-material/ReceiptLong';
import { okData, useGetFinanceOverview } from '@mawi/api-client';
import { PageContainer, PageHeader, StatCard, StatusChip } from '@mawi/ui';
import { formatMoney } from '@mawi/utils';
import Link from 'next/link';
import { FinanceNav } from '@/features/finance/FinanceNav';

export default function FinanceiroVisaoGeralPage() {
  const query = useGetFinanceOverview();
  const overview = okData(query.data);

  return (
    <PageContainer>
      <PageHeader
        title="Financeiro"
        subtitle="Gestão unificada de contas, caixa, contas a receber e contas a pagar"
      />
      <FinanceNav current="visao-geral" />

      <Stack spacing={3}>
        <Stack direction={{ xs: 'column', sm: 'row' }} spacing={2} sx={{ flexWrap: 'wrap' }}>
          <Box sx={{ flex: 1, minWidth: 200 }}>
            <StatCard
              label="Saldo Total em Contas"
              value={formatMoney(overview?.totalBalance ?? 0)}
              hint="Somatório das contas ativas"
            />
          </Box>
          <Box sx={{ flex: 1, minWidth: 200 }}>
            <StatCard
              label="Contas a Receber (Pendente)"
              value={formatMoney(overview?.pendingReceivables ?? 0)}
              hint="Recebíveis em aberto"
            />
          </Box>
          <Box sx={{ flex: 1, minWidth: 200 }}>
            <StatCard
              label="Contas a Pagar (Pendente)"
              value={formatMoney(overview?.pendingPayables ?? 0)}
              hint="Obrigações a pagar"
            />
          </Box>
          <Box sx={{ flex: 1, minWidth: 200 }}>
            <StatCard
              label="Previsão de Fluxo"
              value={formatMoney((overview?.totalBalance ?? 0) + (overview?.pendingReceivables ?? 0) - (overview?.pendingPayables ?? 0))}
              hint="Saldo + Receber - Pagar"
            />
          </Box>
        </Stack>

        <Stack direction={{ xs: 'column', md: 'row' }} spacing={3}>
          <Box sx={{ flex: 1 }}>
            <Card variant="outlined">
              <CardContent>
                <Stack direction="row" justifyContent="space-between" alignItems="center" sx={{ mb: 2 }}>
                  <Typography variant="h6" sx={{ display: 'flex', alignItems: 'center', gap: 1 }}>
                    <AccountBalanceWalletIcon fontSize="small" color="primary" /> Contas Financeiras
                  </Typography>
                  <Button size="small" component={Link} href="/financeiro/contas">
                    Gerenciar
                  </Button>
                </Stack>
                {(!overview?.accounts || overview.accounts.length === 0) ? (
                  <Typography variant="body2" color="text.secondary">Nenhuma conta cadastrada ainda.</Typography>
                ) : (
                  <Stack spacing={1.5}>
                    {overview.accounts.map((acc) => (
                      <Box key={acc.id} sx={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', p: 1, bgcolor: 'action.hover', borderRadius: 1 }}>
                        <Box>
                          <Typography variant="subtitle2">
                            {acc.name} {acc.isDefault && <StatusChip label="Padrão" tone="info" />}
                          </Typography>
                          <Typography variant="caption" color="text.secondary">
                            {acc.type}
                          </Typography>
                        </Box>
                        <Typography variant="subtitle1" fontWeight={600} color={acc.balance < 0 ? 'error.main' : 'text.primary'}>
                          {formatMoney(acc.balance)}
                        </Typography>
                      </Box>
                    ))}
                  </Stack>
                )}
              </CardContent>
            </Card>
          </Box>

          <Box sx={{ flex: 1 }}>
            <Card variant="outlined">
              <CardContent>
                <Stack direction="row" justifyContent="space-between" alignItems="center" sx={{ mb: 2 }}>
                  <Typography variant="h6" sx={{ display: 'flex', alignItems: 'center', gap: 1 }}>
                    <ReceiptLongIcon fontSize="small" color="primary" /> Ações Rápidas
                  </Typography>
                </Stack>
                <Stack direction="row" spacing={2}>
                  <Button
                    variant="outlined"
                    startIcon={<ArrowUpwardIcon color="success" />}
                    component={Link}
                    href="/financeiro/a-receber"
                    fullWidth
                  >
                    Ver Contas a Receber
                  </Button>
                  <Button
                    variant="outlined"
                    startIcon={<ArrowDownwardIcon color="error" />}
                    component={Link}
                    href="/financeiro/a-pagar"
                    fullWidth
                  >
                    Ver Contas a Pagar
                  </Button>
                </Stack>
              </CardContent>
            </Card>
          </Box>
        </Stack>
      </Stack>
    </PageContainer>
  );
}
