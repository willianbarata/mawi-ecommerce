'use client';

import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Stack from '@mui/material/Stack';
import Typography from '@mui/material/Typography';
import { okData, useSearchReturns } from '@mawi/api-client';
import { EmptyState, PageContainer, PageHeader, ResponsiveList, StatusChip } from '@mawi/ui';
import { formatDateTime, formatMoney } from '@mawi/utils';
import { useRouter } from 'next/navigation';
import { useState } from 'react';

const REFUND_LABELS: Record<string, string> = {
  StoreCredit: 'Vale-troca',
  Cash: 'Dinheiro',
  Reversal: 'Estorno',
};

const STATUS_TONES: Record<string, 'progress' | 'success' | 'neutral' | 'info' | 'warning' | 'danger'> = {
  Completed: 'success',
  Pending: 'warning',
  Canceled: 'danger',
};

/** Lista de Devoluções e Trocas (F3-FE-05 / F3-BE-04). */
export default function DevolucoesPage() {
  const router = useRouter();
  const [pagination, setPagination] = useState({ page: 0, pageSize: 25 });
  const query = useSearchReturns({
    page: pagination.page + 1,
    pageSize: pagination.pageSize,
  });
  const data = okData(query.data);

  return (
    <PageContainer>
      <PageHeader
        title="Devoluções e Trocas"
        subtitle={data ? `${data.totalCount} ${data.totalCount === 1 ? 'registro' : 'registros'}` : undefined}
        onBack={() => router.push('/vendas')}
        actions={
          <Stack direction="row" spacing={1}>
            <Button onClick={() => router.push('/vendas')}>Pedidos</Button>
            <Button onClick={() => router.push('/vendas/cupons')}>Cupons</Button>
          </Stack>
        }
      />
      <Stack spacing={2}>
        <ResponsiveList
          rows={data?.items ?? []}
          getRowId={(r) => r.id}
          loading={query.isLoading}
          error={query.isError}
          onRetry={() => query.refetch()}
          onRowClick={(r) => router.push(`/vendas/${r.orderId}`)}
          rowCount={data?.totalCount ?? 0}
          pagination={pagination}
          onPaginationChange={setPagination}
          empty={
            <EmptyState
              title="Nenhuma devolução ou troca registrada"
              description="Quando itens de pedidos entregues forem trocados ou devolvidos, o histórico completo aparecerá aqui."
              action={
                <Button variant="outlined" onClick={() => router.push('/vendas')}>
                  Ver pedidos
                </Button>
              }
            />
          }
          columns={[
            {
              field: 'number',
              headerName: 'Devolução',
              flex: 0.8,
              mobile: 'title',
              render: (r) => `#${r.number}`,
            },
            {
              field: 'customerName',
              headerName: 'Cliente',
              flex: 1.2,
              mobile: 'subtitle',
              render: (r) => r.customerName ?? 'Consumidor',
            },
            {
              field: 'refundMethod',
              headerName: 'Forma de Reembolso',
              flex: 1,
              mobile: 'hidden',
              render: (r) => (
                <Box>
                  <Typography variant="body2">{REFUND_LABELS[r.refundMethod] ?? r.refundMethod}</Typography>
                  {r.exchangeOrderId && (
                    <Typography variant="caption" color="primary">
                      Troca vinculada
                    </Typography>
                  )}
                </Box>
              ),
            },
            {
              field: 'createdOn',
              headerName: 'Data',
              flex: 1,
              mobile: 'hidden',
              render: (r) => formatDateTime(r.createdOn),
            },
            {
              field: 'status',
              headerName: 'Situação',
              flex: 1,
              mobile: 'meta',
              render: (r) => (
                <StatusChip
                  label={r.status === 'Completed' ? 'Concluída' : r.status}
                  tone={STATUS_TONES[r.status] ?? 'neutral'}
                />
              ),
            },
            {
              field: 'total',
              headerName: 'Total Devolvido',
              flex: 1,
              mobile: 'meta',
              align: 'right',
              headerAlign: 'right',
              render: (r) => formatMoney(r.total),
            },
          ]}
        />
      </Stack>
    </PageContainer>
  );
}
