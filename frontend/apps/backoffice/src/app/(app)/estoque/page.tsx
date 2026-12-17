'use client';

import Alert from '@mui/material/Alert';
import Button from '@mui/material/Button';
import FormControlLabel from '@mui/material/FormControlLabel';
import MenuItem from '@mui/material/MenuItem';
import Stack from '@mui/material/Stack';
import Switch from '@mui/material/Switch';
import TextField from '@mui/material/TextField';
import AddIcon from '@mui/icons-material/Add';
import SwapHorizIcon from '@mui/icons-material/SwapHoriz';
import { ApiError, createStockLocation, okData, useGetStockAlerts, useListStockLocations, useSearchStock } from '@mawi/api-client';
import { EmptyState, PageContainer, PageHeader, ResponsiveDialog, ResponsiveList, StatCard, StatusChip } from '@mawi/ui';
import { formatMoney, formatQuantity } from '@mawi/utils';
import { useRouter } from 'next/navigation';
import { useState } from 'react';
import { MovementDialog, TransferDialog } from '@/features/inventory/MovementDialogs';
import { InventoryNav } from '@/features/inventory/InventoryNav';

const KINDS: Record<string, string> = { Store: 'Loja', Warehouse: 'Depósito', Vehicle: 'Veículo' };

/** Estoque (docs/20 §20.5): saldo por local, alertas, lançamentos e transferências. */
export default function EstoquePage() {
  const router = useRouter();
  const [locationId, setLocationId] = useState('');
  const [belowMinimum, setBelowMinimum] = useState(false);
  const [pagination, setPagination] = useState({ page: 0, pageSize: 50 });
  const [dialog, setDialog] = useState<'movement' | 'transfer' | 'location' | null>(null);
  const locations = okData(useListStockLocations({ includeInactive: false }).data) ?? [];
  const alerts = okData(useGetStockAlerts({ expiringInDays: 30 }).data) ?? [];
  const query = useSearchStock({ locationId: locationId || undefined, belowMinimum: belowMinimum || undefined, page: pagination.page + 1, pageSize: pagination.pageSize });
  const data = okData(query.data);
  const refresh = () => {
    setDialog(null);
    query.refetch();
  };

  const below = alerts.filter((a) => a.kind === 'below_minimum').length;
  const expiring = alerts.filter((a) => a.kind === 'expiring_lot').length;
  const value = (data?.items ?? []).reduce((sum, i) => sum + i.stockValue, 0);

  return (
    <PageContainer>
      <PageHeader
        title="Estoque"
        subtitle={data ? `${data.totalCount} itens com saldo` : undefined}
        actions={
          <Stack direction="row" spacing={1}>
            <Button startIcon={<SwapHorizIcon />} onClick={() => setDialog('transfer')} sx={{ display: { xs: 'none', sm: 'inline-flex' } }}>Transferir</Button>
            <Button variant="contained" startIcon={<AddIcon />} onClick={() => setDialog('movement')}>Lançar</Button>
          </Stack>
        }
      />
      <InventoryNav current="saldos" />
      <Stack spacing={2}>
        <Stack direction={{ xs: 'column', sm: 'row' }} spacing={2}>
          <StatCard label="Abaixo do mínimo" value={String(below)} hint="Sugestão de compra até o máximo" />
          <StatCard label="Lotes vencendo em 30 dias" value={String(expiring)} />
          <StatCard label="Valor em estoque (página)" value={formatMoney(value)} hint="Pelo custo médio" />
        </Stack>
        {alerts.length > 0 && (
          <Alert severity="warning" action={<Button color="inherit" onClick={() => setBelowMinimum(true)}>Ver</Button>}>
            {alerts.slice(0, 3).map((a) => (a.kind === 'expiring_lot' ? `${a.itemName} (lote ${a.lotNumber})` : a.itemName)).join(' · ')}
            {alerts.length > 3 ? ` e mais ${alerts.length - 3}` : ''}
          </Alert>
        )}
        <Stack direction={{ xs: 'column', sm: 'row' }} spacing={2} sx={{ alignItems: { sm: 'center' } }}>
          <TextField select label="Local" value={locationId} onChange={(e) => setLocationId(e.target.value)} sx={{ minWidth: 220 }}>
            <MenuItem value="">Todos os locais</MenuItem>
            {locations.map((l) => <MenuItem key={l.id} value={l.id}>{l.name}</MenuItem>)}
          </TextField>
          <FormControlLabel control={<Switch checked={belowMinimum} onChange={(e) => setBelowMinimum(e.target.checked)} />} label="Só abaixo do mínimo" />
          <Button onClick={() => setDialog('location')}>Novo local</Button>
        </Stack>
        <ResponsiveList
          rows={data?.items ?? []}
          getRowId={(r) => r.id}
          loading={query.isLoading}
          error={query.isError}
          onRetry={() => query.refetch()}
          onRowClick={(r) => router.push(`/estoque/item/${r.itemId}`)}
          rowCount={data?.totalCount ?? 0}
          pagination={pagination}
          onPaginationChange={setPagination}
          empty={
            <EmptyState
              title={belowMinimum ? 'Nada abaixo do mínimo' : 'Nenhum saldo lançado'}
              description="Lance o saldo inicial, uma entrada avulsa ou importe o XML da nota do fornecedor."
              action={<Button variant="contained" onClick={() => setDialog('movement')}>Lançar saldo</Button>}
            />
          }
          columns={[
            { field: 'itemName', headerName: 'Item', flex: 2, mobile: 'title' },
            { field: 'onHand', headerName: 'Saldo', flex: 1, mobile: 'trailing', render: (r) => formatQuantity(r.onHand, r.unit) },
            { field: 'available', headerName: 'Disponível', flex: 1, mobile: 'hidden', render: (r) => formatQuantity(r.available, r.unit) },
            { field: 'locationName', headerName: 'Local', flex: 1, mobile: 'subtitle', render: (r) => (r.bin ? `${r.locationName} · ${r.bin}` : r.locationName) },
            { field: 'averageCost', headerName: 'Custo médio', flex: 1, mobile: 'hidden', render: (r) => formatMoney(r.averageCost) },
            { field: 'belowMinimum', headerName: 'Situação', flex: 1, mobile: 'meta', render: (r) => (r.belowMinimum ? <StatusChip label="Abaixo do mínimo" tone="warning" /> : r.onHand < 0 ? <StatusChip label="Negativo" tone="danger" /> : null) },
          ]}
        />
      </Stack>
      <MovementDialog open={dialog === 'movement'} onClose={() => setDialog(null)} onDone={refresh} locations={locations} />
      <TransferDialog open={dialog === 'transfer'} onClose={() => setDialog(null)} onDone={refresh} locations={locations} />
      <LocationDialog open={dialog === 'location'} onClose={() => setDialog(null)} onDone={() => { setDialog(null); window.location.reload(); }} />
    </PageContainer>
  );
}

function LocationDialog({ open, onClose, onDone }: { open: boolean; onClose: () => void; onDone: () => void }) {
  const [name, setName] = useState('');
  const [kind, setKind] = useState('Warehouse');
  const [allowNegative, setAllowNegative] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const save = async () => {
    try {
      await createStockLocation({ id: null, name, kind, establishmentId: null, allowNegative, isActive: true, isDefault: false });
      setName('');
      onDone();
    } catch (e) {
      setError(e instanceof ApiError ? e.message : 'Não foi possível salvar.');
    }
  };
  return (
    <ResponsiveDialog open={open} title="Novo local de estoque" onClose={onClose} actions={<><Button onClick={onClose}>Cancelar</Button><Button variant="contained" onClick={save} disabled={!name.trim()}>Salvar</Button></>}>
      <Stack spacing={2} sx={{ pt: 1 }}>
        <TextField label="Nome" value={name} onChange={(e) => setName(e.target.value)} placeholder="Ex.: Depósito dos fundos" autoFocus />
        <TextField select label="Tipo" value={kind} onChange={(e) => setKind(e.target.value)}>
          {Object.entries(KINDS).map(([k, v]) => <MenuItem key={k} value={k}>{v}</MenuItem>)}
        </TextField>
        <FormControlLabel control={<Switch checked={allowNegative} onChange={(e) => setAllowNegative(e.target.checked)} />} label="Permitir saldo negativo (vender sem estoque)" />
        {error && <Alert severity="error">{error}</Alert>}
      </Stack>
    </ResponsiveDialog>
  );
}
