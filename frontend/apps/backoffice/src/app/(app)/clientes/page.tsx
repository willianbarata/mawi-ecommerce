'use client';

import Button from '@mui/material/Button';
import Fab from '@mui/material/Fab';
import Stack from '@mui/material/Stack';
import PersonAddAlt1Icon from '@mui/icons-material/PersonAddAlt1';
import { okData, useSearchCustomers } from '@orbe/api-client';
import { EmptyState, PageContainer, PageHeader, ResponsiveList, SearchField, StatusChip } from '@orbe/ui';
import { formatCpfCnpj, formatPhone } from '@orbe/utils';
import { useTranslations } from 'next-intl';
import { useRouter } from 'next/navigation';
import { useState } from 'react';
import { CustomerQuickDialog } from '@/features/customers/CustomerQuickDialog';

/** Clientes (docs/20 §20.6): busca universal por nome, telefone, documento, placa, IMEI ou nome do pet. */
export default function ClientesPage() {
  const t = useTranslations();
  const router = useRouter();
  const [q, setQ] = useState('');
  const [creating, setCreating] = useState(false);
  const [pagination, setPagination] = useState({ page: 0, pageSize: 25 });
  const query = useSearchCustomers({ q: q || undefined, page: pagination.page + 1, pageSize: pagination.pageSize });
  const data = okData(query.data);

  return (
    <PageContainer>
      <PageHeader
        title={t('nav.customers')}
        subtitle={data ? `${data.totalCount} cadastrados` : undefined}
        actions={
          <>
            <Button onClick={() => router.push('/clientes/importar')}>Importar</Button>
            <Button variant="contained" startIcon={<PersonAddAlt1Icon />} onClick={() => setCreating(true)} sx={{ display: { xs: 'none', md: 'inline-flex' } }}>Novo cliente</Button>
          </>
        }
      />
      <Stack spacing={2}>
        <SearchField value={q} onChange={setQ} placeholder="Nome, telefone, CPF/CNPJ, placa, IMEI ou pet" />
        <ResponsiveList
          rows={data?.items ?? []}
          getRowId={(r) => r.id}
          loading={query.isLoading}
          error={query.isError}
          onRetry={() => query.refetch()}
          onRowClick={(r) => router.push(`/clientes/${r.id}`)}
          rowCount={data?.totalCount ?? 0}
          pagination={pagination}
          onPaginationChange={setPagination}
          empty={
            <EmptyState
              title={q ? 'Ninguém encontrado' : 'Nenhum cliente ainda'}
              description={q ? 'Tente pelo telefone, documento ou placa.' : 'Cadastre no balcão em segundos: só o nome é obrigatório.'}
              action={!q && <Button variant="contained" onClick={() => setCreating(true)}>Novo cliente</Button>}
            />
          }
          columns={[
            { field: 'name', headerName: 'Nome', flex: 2, mobile: 'title' },
            { field: 'phone', headerName: 'Celular', flex: 1, mobile: 'subtitle', render: (r) => (r.phone ? formatPhone(r.phone) : '—') },
            { field: 'document', headerName: 'CPF/CNPJ', flex: 1, mobile: 'hidden', render: (r) => (r.document ? formatCpfCnpj(r.document) : '—') },
            { field: 'tags', headerName: 'Etiquetas', flex: 1, mobile: 'meta', render: (r) => r.tags.map((tag) => <StatusChip key={tag} label={tag} tone="info" />) },
            { field: 'assets', headerName: 'Itens', flex: 1, mobile: 'trailing', render: (r) => (r.assets ? `${r.assets}` : '') },
          ]}
        />
      </Stack>
      <Fab color="primary" aria-label="Novo cliente" onClick={() => setCreating(true)} sx={{ position: 'fixed', right: 16, bottom: 80, display: { md: 'none' } }}>
        <PersonAddAlt1Icon />
      </Fab>
      <CustomerQuickDialog open={creating} onClose={() => setCreating(false)} onCreated={(id) => { setCreating(false); router.push(`/clientes/${id}`); }} />
    </PageContainer>
  );
}
