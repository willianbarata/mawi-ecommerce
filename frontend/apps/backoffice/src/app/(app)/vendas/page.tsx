'use client';

import Button from '@mui/material/Button';
import Chip from '@mui/material/Chip';
import Fab from '@mui/material/Fab';
import Stack from '@mui/material/Stack';
import AddIcon from '@mui/icons-material/Add';
import { okData, useSearchOrders } from '@mawi/api-client';
import { EmptyState, PageContainer, PageHeader, ResponsiveList, SearchField, StatusChip } from '@mawi/ui';
import { formatDateTime, formatMoney } from '@mawi/utils';
import { useRouter } from 'next/navigation';
import { useState } from 'react';
import { CHANNEL_LABELS, ORDER_STATUS, PAYMENT_STATUS } from '@/features/sales/labels';

const FILTERS: { key: string; label: string; status?: string; payment?: string }[] = [
  { key: 'all', label: 'Todos' },
  { key: 'open', label: 'Recebidos', status: 'Placed' },
  { key: 'prep', label: 'Em preparo', status: 'InPreparation' },
  { key: 'ready', label: 'Prontos', status: 'Ready' },
  { key: 'unpaid', label: 'A receber', payment: 'Unpaid' },
  { key: 'done', label: 'Concluídos', status: 'Completed' },
  { key: 'draft', label: 'Rascunhos', status: 'Draft' },
  { key: 'canceled', label: 'Cancelados', status: 'Canceled' },
];

/** Pedidos de todos os canais (F3-FE-01): busca por número (#123), nome ou telefone do cliente. */
export default function VendasPage() {
  const router = useRouter();
  const [q, setQ] = useState('');
  const [filter, setFilter] = useState('all');
  const [pagination, setPagination] = useState({ page: 0, pageSize: 25 });
  const f = FILTERS.find((x) => x.key === filter)!;
  const query = useSearchOrders({ q: q || undefined, status: f.status, paymentStatus: f.payment, page: pagination.page + 1, pageSize: pagination.pageSize });
  const data = okData(query.data);

  return (
    <PageContainer>
      <PageHeader
        title="Pedidos"
        subtitle={data ? `${data.totalCount} ${data.totalCount === 1 ? 'pedido' : 'pedidos'}` : undefined}
        actions={
          <>
            <Button onClick={() => router.push('/vendas/devolucoes')}>Devoluções</Button>
            <Button onClick={() => router.push('/vendas/orcamentos')}>Orçamentos</Button>
            <Button onClick={() => router.push('/vendas/cupons')}>Cupons</Button>
            <Button variant="contained" startIcon={<AddIcon />} onClick={() => router.push('/vendas/novo')} sx={{ display: { xs: 'none', md: 'inline-flex' } }}>Novo pedido</Button>
          </>
        }
      />
      <Stack spacing={2}>
        <SearchField value={q} onChange={setQ} placeholder="Número do pedido, nome ou telefone do cliente" />
        <Stack direction="row" spacing={1} sx={{ overflowX: 'auto', pb: 0.5 }}>
          {FILTERS.map((x) => (
            <Chip key={x.key} label={x.label} color={filter === x.key ? 'primary' : 'default'} variant={filter === x.key ? 'filled' : 'outlined'} onClick={() => { setFilter(x.key); setPagination((p) => ({ ...p, page: 0 })); }} />
          ))}
        </Stack>
        <ResponsiveList
          rows={data?.items ?? []}
          getRowId={(r) => r.id}
          loading={query.isLoading}
          error={query.isError}
          onRetry={() => query.refetch()}
          onRowClick={(r) => router.push(`/vendas/${r.id}`)}
          rowCount={data?.totalCount ?? 0}
          pagination={pagination}
          onPaginationChange={setPagination}
          empty={
            <EmptyState
              title={q || filter !== 'all' ? 'Nenhum pedido encontrado' : 'Nenhum pedido ainda'}
              description="Lance pedidos do balcão, telefone ou WhatsApp. Os da loja virtual e do cardápio aparecem aqui sozinhos."
              action={<Button variant="contained" onClick={() => router.push('/vendas/novo')}>Novo pedido</Button>}
            />
          }
          columns={[
            { field: 'number', headerName: 'Pedido', flex: 0.6, mobile: 'title', render: (r) => (r.number ? `#${r.number}` : 'Rascunho') },
            { field: 'customerName', headerName: 'Cliente', flex: 1.4, mobile: 'subtitle', render: (r) => r.customerName ?? 'Consumidor' },
            { field: 'channel', headerName: 'Canal', flex: 1, mobile: 'hidden', render: (r) => CHANNEL_LABELS[r.channel] ?? r.channel },
            { field: 'createdAt', headerName: 'Quando', flex: 1, mobile: 'hidden', render: (r) => formatDateTime(r.createdAt) },
            { field: 'status', headerName: 'Situação', flex: 1, mobile: 'meta', render: (r) => <StatusChip label={ORDER_STATUS[r.status]?.label ?? r.status} tone={ORDER_STATUS[r.status]?.tone} /> },
            { field: 'paymentStatus', headerName: 'Pagamento', flex: 1, mobile: 'hidden', render: (r) => (r.status === 'Canceled' ? '—' : <StatusChip label={PAYMENT_STATUS[r.paymentStatus]?.label ?? r.paymentStatus} tone={PAYMENT_STATUS[r.paymentStatus]?.tone} />) },
            { field: 'total', headerName: 'Total', flex: 0.8, mobile: 'meta', align: 'right', headerAlign: 'right', render: (r) => formatMoney(r.total) },
          ]}
        />
      </Stack>
      <Fab color="primary" aria-label="Novo pedido" onClick={() => router.push('/vendas/novo')} sx={{ position: 'fixed', right: 16, bottom: 88, display: { md: 'none' } }}>
        <AddIcon />
      </Fab>
    </PageContainer>
  );
}
