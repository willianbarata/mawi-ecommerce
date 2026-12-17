'use client';

import Button from '@mui/material/Button';
import Fab from '@mui/material/Fab';
import Snackbar from '@mui/material/Snackbar';
import Stack from '@mui/material/Stack';
import AddIcon from '@mui/icons-material/Add';
import {
  createTemplateItem,
  getListTemplateItemsQueryKey,
  updateTemplateItem,
  useListTemplateItems,
  type TemplateItemDto,
} from '@mawi/api-client';
import { EmptyState, PageContainer, PageHeader, ResponsiveList, SearchField, StatusChip } from '@mawi/ui';
import { formatMoney } from '@mawi/utils';
import { useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { TemplateItemForm, type TemplateItemFormValues } from '@/features/template-items/TemplateItemForm';

/**
 * Tela modelo (template "Lista" de docs/50 §8): busca, lista responsiva, criação e edição.
 * Copie este padrão para Catálogo, Clientes etc.
 */
export default function ItensPage() {
  const queryClient = useQueryClient();
  const [search, setSearch] = useState('');
  const [pagination, setPagination] = useState({ page: 0, pageSize: 25 });
  const [editing, setEditing] = useState<TemplateItemDto | 'new' | null>(null);
  const [toast, setToast] = useState<string | null>(null);

  const query = useListTemplateItems({ q: search || undefined, page: pagination.page + 1, pageSize: pagination.pageSize });
  const data = query.data?.status === 200 ? query.data.data : undefined;

  const save = async (values: TemplateItemFormValues) => {
    const body = { name: values.name, description: values.description || null, price: values.price };
    if (editing === 'new') {
      await createTemplateItem(body);
      setToast('Item criado.');
    } else if (editing) {
      await updateTemplateItem(editing.id, body);
      setToast('Item atualizado.');
    }
    setEditing(null);
    await queryClient.invalidateQueries({ queryKey: getListTemplateItemsQueryKey() });
  };

  return (
    <PageContainer>
      <PageHeader
        title="Itens"
        subtitle={data ? `${data.totalCount} cadastrados` : undefined}
        actions={
          <Button variant="contained" startIcon={<AddIcon />} onClick={() => setEditing('new')} sx={{ display: { xs: 'none', md: 'inline-flex' } }}>
            Novo item
          </Button>
        }
      />

      <Stack spacing={2}>
        <SearchField value={search} onChange={setSearch} placeholder="Buscar por nome" />
        <ResponsiveList
          rows={data?.items ?? []}
          getRowId={(row) => row.id}
          loading={query.isLoading}
          error={query.isError}
          onRetry={() => query.refetch()}
          onRowClick={(row) => setEditing(row)}
          rowCount={data?.totalCount ?? 0}
          pagination={pagination}
          onPaginationChange={setPagination}
          empty={
            <EmptyState
              title={search ? 'Nenhum item encontrado' : 'Cadastre seu primeiro item'}
              description={search ? 'Tente outro termo de busca.' : 'Os itens aparecem aqui e ficam disponíveis para venda.'}
              action={!search && <Button variant="contained" onClick={() => setEditing('new')}>Novo item</Button>}
            />
          }
          columns={[
            { field: 'name', headerName: 'Nome', flex: 2, mobile: 'title' },
            { field: 'description', headerName: 'Descrição', flex: 2, mobile: 'subtitle' },
            { field: 'price', headerName: 'Preço', flex: 1, mobile: 'trailing', render: (row) => formatMoney(row.price) },
            {
              field: 'status',
              headerName: 'Situação',
              flex: 1,
              mobile: 'meta',
              render: (row) => <StatusChip label={row.status === 'Active' ? 'Ativo' : 'Inativo'} tone={row.status === 'Active' ? 'success' : 'neutral'} />,
            },
          ]}
        />
      </Stack>

      <Fab color="primary" aria-label="Novo item" onClick={() => setEditing('new')} sx={{ position: 'fixed', right: 16, bottom: 80, display: { md: 'none' } }}>
        <AddIcon />
      </Fab>

      {editing && (
        <TemplateItemForm
          open
          title={editing === 'new' ? 'Novo item' : 'Editar item'}
          initial={editing === 'new' ? undefined : { name: editing.name, description: editing.description ?? '', price: editing.price }}
          onClose={() => setEditing(null)}
          onSubmit={save}
        />
      )}

      <Snackbar open={!!toast} autoHideDuration={3000} onClose={() => setToast(null)} message={toast} />
    </PageContainer>
  );
}
