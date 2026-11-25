'use client';

import Button from '@mui/material/Button';
import AddIcon from '@mui/icons-material/Add';
import { okData, useListPriceLists, type PriceListDto } from '@orbe/api-client';
import { EmptyState, PageContainer, PageHeader, ResponsiveList, StatusChip } from '@orbe/ui';
import { formatDate } from '@orbe/utils';
import { useRouter } from 'next/navigation';
import { CHANNELS } from '@/features/catalog/labels';

function describeScope(l: Pick<PriceListDto, 'customerId' | 'customerTag' | 'channel'>): string {
  if (l.customerId) return 'Cliente específico';
  if (l.customerTag) return `Clientes com a etiqueta "${l.customerTag}"`;
  if (l.channel) return `Canal: ${CHANNELS[l.channel] ?? l.channel}`;
  return 'Todos os clientes e canais';
}

/** Tabelas de preço (RN-CAT-02): a mais específica vence — cliente > etiqueta > canal > unidade. */
export default function PrecosPage() {
  const router = useRouter();
  const query = useListPriceLists();
  const lists = okData(query.data) ?? [];

  return (
    <PageContainer>
      <PageHeader
        title="Tabelas de preço"
        subtitle="Preço de atacado, revenda ou por canal. Sem tabela, vale o preço do item."
        onBack={() => router.push('/catalogo')}
        actions={<Button variant="contained" startIcon={<AddIcon />} onClick={() => router.push('/catalogo/precos/novo')}>Nova tabela</Button>}
      />
      <ResponsiveList
        rows={lists}
        getRowId={(r) => r.id}
        loading={query.isLoading}
        error={query.isError}
        onRetry={() => query.refetch()}
        onRowClick={(r) => router.push(`/catalogo/precos/${r.id}`)}
        empty={<EmptyState title="Nenhuma tabela de preço" description="Crie uma tabela para revenda (por etiqueta do cliente), para a loja online ou com preço por quantidade." action={<Button variant="contained" onClick={() => router.push('/catalogo/precos/novo')}>Nova tabela</Button>} />}
        columns={[
          { field: 'name', headerName: 'Tabela', flex: 2, mobile: 'title' },
          { field: 'channel', headerName: 'Vale para', flex: 2, mobile: 'subtitle', render: (r) => describeScope(r) },
          { field: 'entries', headerName: 'Itens', flex: 1, mobile: 'trailing', render: (r) => `${r.entries.length}` },
          { field: 'validUntil', headerName: 'Vigência', flex: 1, mobile: 'hidden', render: (r) => (r.validFrom || r.validUntil ? `${r.validFrom ? formatDate(r.validFrom) : '…'} a ${r.validUntil ? formatDate(r.validUntil) : '…'}` : 'Sempre') },
          { field: 'isActive', headerName: 'Situação', flex: 1, mobile: 'meta', render: (r) => <StatusChip label={r.isActive ? 'Ativa' : 'Inativa'} tone={r.isActive ? 'success' : 'neutral'} /> },
        ]}
      />
    </PageContainer>
  );
}
