'use client';

import Button from '@mui/material/Button';
import Chip from '@mui/material/Chip';
import Stack from '@mui/material/Stack';
import AddIcon from '@mui/icons-material/Add';
import { okData, useSearchQuotes } from '@mawi/api-client';
import { EmptyState, PageContainer, PageHeader, ResponsiveList, SearchField, StatusChip } from '@mawi/ui';
import { formatMoney } from '@mawi/utils';
import { useRouter } from 'next/navigation';
import { useState } from 'react';
import { dateOnly, quoteStatus } from '@/features/sales/labels';

/** Orçamentos (F3-BE-02): abertos, vencidos, convertidos em pedido e recusados. */
export default function OrcamentosPage() {
  const router = useRouter();
  const [q, setQ] = useState('');
  const [status, setStatus] = useState<string | undefined>('Open');
  const query = useSearchQuotes({ q: q || undefined, status, page: 1, pageSize: 50 });
  const data = okData(query.data);

  return (
    <PageContainer>
      <PageHeader
        title="Orçamentos"
        onBack={() => router.push('/vendas')}
        actions={<Button variant="contained" startIcon={<AddIcon />} onClick={() => router.push('/vendas/orcamentos/novo')}>Novo orçamento</Button>}
      />
      <Stack spacing={2}>
        <SearchField value={q} onChange={setQ} placeholder="Número do orçamento, nome ou telefone do cliente" />
        <Stack direction="row" spacing={1}>
          {[['Open', 'Abertos'], ['Converted', 'Convertidos'], ['Rejected', 'Recusados'], [undefined, 'Todos']].map(([value, label]) => (
            <Chip key={label} label={label} color={status === value ? 'primary' : 'default'} variant={status === value ? 'filled' : 'outlined'} onClick={() => setStatus(value)} />
          ))}
        </Stack>
        <ResponsiveList
          rows={data?.items ?? []}
          getRowId={(r) => r.id}
          loading={query.isLoading}
          error={query.isError}
          onRetry={() => query.refetch()}
          onRowClick={(r) => router.push(`/vendas/orcamentos/${r.id}`)}
          empty={<EmptyState title="Nenhum orçamento" description="Monte o orçamento, envie em PDF ou pelo WhatsApp e converta em pedido quando o cliente aprovar." action={<Button variant="contained" onClick={() => router.push('/vendas/orcamentos/novo')}>Novo orçamento</Button>} />}
          columns={[
            { field: 'number', headerName: 'Orçamento', flex: 0.6, mobile: 'title', render: (r) => `#${r.number}` },
            { field: 'customerName', headerName: 'Cliente', flex: 1.5, mobile: 'subtitle', render: (r) => r.customerName ?? '—' },
            { field: 'validUntil', headerName: 'Válido até', flex: 1, mobile: 'hidden', render: (r) => dateOnly(r.validUntil) },
            { field: 'status', headerName: 'Situação', flex: 1, mobile: 'meta', render: (r) => { const s = quoteStatus(r.status, r.expired); return <StatusChip label={s.label} tone={s.tone} />; } },
            { field: 'total', headerName: 'Total', flex: 0.8, mobile: 'meta', align: 'right', headerAlign: 'right', render: (r) => formatMoney(r.total) },
          ]}
        />
      </Stack>
    </PageContainer>
  );
}
