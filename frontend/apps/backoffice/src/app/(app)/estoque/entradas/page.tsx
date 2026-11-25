'use client';

import Alert from '@mui/material/Alert';
import Button from '@mui/material/Button';
import Stack from '@mui/material/Stack';
import UploadFileIcon from '@mui/icons-material/UploadFile';
import { ApiError, importPurchaseEntryXml, okData, useListPurchaseEntries } from '@orbe/api-client';
import { EmptyState, PageContainer, PageHeader, ResponsiveList, StatusChip } from '@orbe/ui';
import { formatDate, formatMoney } from '@orbe/utils';
import { useRouter } from 'next/navigation';
import { useRef, useState } from 'react';
import { InventoryNav } from '@/features/inventory/InventoryNav';
import { ENTRY_STATUS } from '@/features/inventory/labels';

/** Entradas de mercadoria: importar o XML da NF-e do fornecedor (CA-INV-01) e acompanhar as lançadas. */
export default function EntradasPage() {
  const router = useRouter();
  const fileRef = useRef<HTMLInputElement>(null);
  const [pagination, setPagination] = useState({ page: 0, pageSize: 25 });
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const query = useListPurchaseEntries({ page: pagination.page + 1, pageSize: pagination.pageSize });
  const data = okData(query.data);

  const importFile = async (file: File) => {
    setError(null);
    setBusy(true);
    try {
      const xml = await file.text();
      const id = okData(await importPurchaseEntryXml({ xml, locationId: null }));
      if (id) router.push(`/estoque/entradas/${id}`);
    } catch (e) {
      setError(e instanceof ApiError ? e.message : 'Não foi possível importar o arquivo.');
    } finally {
      setBusy(false);
      if (fileRef.current) fileRef.current.value = '';
    }
  };

  return (
    <PageContainer>
      <PageHeader
        title="Estoque"
        actions={<Button variant="contained" startIcon={<UploadFileIcon />} disabled={busy} onClick={() => fileRef.current?.click()}>Importar XML da nota</Button>}
      />
      <InventoryNav current="entradas" />
      <input ref={fileRef} type="file" accept=".xml,text/xml,application/xml" hidden aria-label="Arquivo XML da NF-e" onChange={(e) => e.target.files?.[0] && importFile(e.target.files[0])} />
      <Stack spacing={2}>
        {error && <Alert severity="error">{error}</Alert>}
        <ResponsiveList
          rows={data?.items ?? []}
          getRowId={(r) => r.id}
          loading={query.isLoading}
          error={query.isError}
          onRetry={() => query.refetch()}
          onRowClick={(r) => router.push(`/estoque/entradas/${r.id}`)}
          rowCount={data?.totalCount ?? 0}
          pagination={pagination}
          onPaginationChange={setPagination}
          empty={
            <EmptyState
              title="Nenhuma entrada ainda"
              description="Importe o XML que o fornecedor envia junto com a nota: os itens já conhecidos são vinculados sozinhos."
              action={<Button variant="contained" onClick={() => fileRef.current?.click()}>Importar XML</Button>}
            />
          }
          columns={[
            { field: 'supplierName', headerName: 'Fornecedor', flex: 2, mobile: 'title', render: (r) => r.supplierName ?? 'Sem fornecedor' },
            { field: 'invoiceNumber', headerName: 'Nota', flex: 1, mobile: 'subtitle', render: (r) => [r.invoiceNumber && `NF ${r.invoiceNumber}`, r.issuedAt && formatDate(r.issuedAt)].filter(Boolean).join(' · ') },
            { field: 'total', headerName: 'Total', flex: 1, mobile: 'trailing', render: (r) => formatMoney(r.total) },
            { field: 'unlinkedLines', headerName: 'A vincular', flex: 1, mobile: 'hidden', render: (r) => (r.status === 'Draft' && r.unlinkedLines > 0 ? `${r.unlinkedLines} de ${r.lines}` : '') },
            { field: 'status', headerName: 'Situação', flex: 1, mobile: 'meta', render: (r) => <StatusChip label={ENTRY_STATUS[r.status]?.label ?? r.status} tone={ENTRY_STATUS[r.status]?.tone ?? 'neutral'} /> },
          ]}
        />
      </Stack>
    </PageContainer>
  );
}
