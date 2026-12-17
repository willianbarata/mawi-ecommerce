'use client';

import Avatar from '@mui/material/Avatar';
import Button from '@mui/material/Button';
import Chip from '@mui/material/Chip';
import Fab from '@mui/material/Fab';
import Stack from '@mui/material/Stack';
import AddIcon from '@mui/icons-material/Add';
import { okData, useListCategories, useSearchCatalogItems } from '@mawi/api-client';
import { EmptyState, PageContainer, PageHeader, ResponsiveList, SearchField, StatusChip } from '@mawi/ui';
import { formatMoney } from '@mawi/utils';
import { useTranslations } from 'next-intl';
import { useRouter } from 'next/navigation';
import { useState } from 'react';
import { CatalogMenu } from '@/features/catalog/CatalogMenu';
import { ITEM_TYPES } from '@/features/catalog/labels';

/** Catálogo (docs/20 §20.4): busca por nome, SKU, código de barras ou OEM, filtros por categoria e tipo. */
export default function CatalogoPage() {
  const t = useTranslations();
  const router = useRouter();
  const [q, setQ] = useState('');
  const [categoryId, setCategoryId] = useState<string | undefined>();
  const [type, setType] = useState<string | undefined>();
  const [pagination, setPagination] = useState({ page: 0, pageSize: 25 });
  const categories = okData(useListCategories().data) ?? [];
  const query = useSearchCatalogItems({ q: q || undefined, categoryId, type, page: pagination.page + 1, pageSize: pagination.pageSize });
  const data = okData(query.data);

  return (
    <PageContainer>
      <PageHeader
        title={t('nav.catalog')}
        subtitle={data ? `${data.totalCount} itens` : undefined}
        actions={
          <>
            <CatalogMenu />
            <Button variant="contained" startIcon={<AddIcon />} onClick={() => router.push('/catalogo/novo')} sx={{ display: { xs: 'none', md: 'inline-flex' } }}>Novo item</Button>
          </>
        }
      />
      <Stack spacing={2}>
        <SearchField value={q} onChange={setQ} placeholder="Buscar por nome, SKU, código de barras ou OEM" />
        <Stack direction="row" spacing={1} sx={{ overflowX: 'auto', pb: 0.5 }}>
          {Object.entries(ITEM_TYPES).map(([value, label]) => (
            <Chip key={value} label={label} color={type === value ? 'primary' : 'default'} onClick={() => setType(type === value ? undefined : value)} />
          ))}
          {categories.filter((c) => !c.parentId).map((c) => (
            <Chip key={c.id} label={c.name} variant="outlined" color={categoryId === c.id ? 'primary' : 'default'} onClick={() => setCategoryId(categoryId === c.id ? undefined : c.id)} />
          ))}
        </Stack>
        <ResponsiveList
          rows={data?.items ?? []}
          getRowId={(r) => r.id}
          loading={query.isLoading}
          error={query.isError}
          onRetry={() => query.refetch()}
          onRowClick={(r) => router.push(`/catalogo/${r.id}`)}
          rowCount={data?.totalCount ?? 0}
          pagination={pagination}
          onPaginationChange={setPagination}
          empty={
            <EmptyState
              title={q ? 'Nada encontrado' : 'Cadastre seu primeiro item'}
              description={q ? 'Tente outro termo ou código.' : 'Cadastre um a um ou importe uma planilha.'}
              action={!q && (
                <Stack direction="row" spacing={1}>
                  <Button variant="contained" onClick={() => router.push('/catalogo/novo')}>Novo item</Button>
                  <Button onClick={() => router.push('/catalogo/importar')}>Importar planilha</Button>
                </Stack>
              )}
            />
          }
          columns={[
            {
              field: 'name', headerName: 'Nome', flex: 3, mobile: 'title',
              render: (r) => (
                <Stack direction="row" spacing={1} sx={{ alignItems: 'center', height: '100%' }}>
                  <Avatar variant="rounded" src={r.image ?? undefined} alt="" sx={{ width: 32, height: 32 }}>{r.name.slice(0, 1)}</Avatar>
                  <span>{r.name}</span>
                </Stack>
              ),
            },
            { field: 'sku', headerName: 'SKU', flex: 1, mobile: 'subtitle' },
            { field: 'type', headerName: 'Tipo', flex: 1, mobile: 'meta', render: (r) => <StatusChip label={ITEM_TYPES[r.type] ?? r.type} tone="neutral" /> },
            { field: 'variants', headerName: 'Variações', flex: 1, mobile: 'hidden', render: (r) => (r.variants ? `${r.variants}` : '—') },
            { field: 'price', headerName: 'Preço', flex: 1, mobile: 'trailing', render: (r) => formatMoney(r.price) },
          ]}
        />
      </Stack>
      <Fab color="primary" aria-label="Novo item" onClick={() => router.push('/catalogo/novo')} sx={{ position: 'fixed', right: 16, bottom: 80, display: { md: 'none' } }}>
        <AddIcon />
      </Fab>
    </PageContainer>
  );
}
