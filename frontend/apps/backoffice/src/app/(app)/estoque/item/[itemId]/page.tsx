'use client';

import Alert from '@mui/material/Alert';
import Button from '@mui/material/Button';
import Card from '@mui/material/Card';
import CardContent from '@mui/material/CardContent';
import Grid from '@mui/material/Grid';
import Stack from '@mui/material/Stack';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import { ApiError, okData, setStockLimits, useGetCatalogItem, useGetKardex, useListLots, useListStockLocations, useSearchStock, type StockItemDto } from '@mawi/api-client';
import { LoadingSkeleton, PageContainer, PageHeader, QuantityField, ResponsiveList, StatusChip } from '@mawi/ui';
import { formatDate, formatDateTime, formatMoney, formatQuantity } from '@mawi/utils';
import { useParams, useRouter } from 'next/navigation';
import { useEffect, useState } from 'react';
import { MOVEMENT_LABELS, MovementDialog, TransferDialog } from '@/features/inventory/MovementDialogs';

/** Ficha de estoque do item: saldo por local, mínimo/máximo e localização, lotes e kardex. */
export default function EstoqueItemPage() {
  const { itemId } = useParams<{ itemId: string }>();
  const router = useRouter();
  const item = okData(useGetCatalogItem(itemId).data);
  const locations = okData(useListStockLocations({ includeInactive: false }).data) ?? [];
  const stock = useSearchStock({ itemId, pageSize: 100 });
  const lots = useListLots({ itemId });
  const [pagination, setPagination] = useState({ page: 0, pageSize: 25 });
  const kardex = useGetKardex(itemId, { page: pagination.page + 1, pageSize: pagination.pageSize });
  const [dialog, setDialog] = useState<'movement' | 'transfer' | null>(null);
  const rows = okData(stock.data)?.items ?? [];
  const locationName = (id: string) => locations.find((l) => l.id === id)?.name ?? '-';
  const picked = item ? { id: item.id, name: item.name, sku: item.sku, unit: item.unit } : null;
  const refresh = () => {
    setDialog(null);
    stock.refetch();
    lots.refetch();
    kardex.refetch();
  };

  if (!item) return <PageContainer><LoadingSkeleton /></PageContainer>;

  return (
    <PageContainer maxWidth="lg">
      <PageHeader
        title={item.name}
        subtitle={item.sku ?? undefined}
        onBack={() => router.push('/estoque')}
        actions={
          <Stack direction="row" spacing={1}>
            <Button onClick={() => setDialog('transfer')}>Transferir</Button>
            <Button variant="contained" onClick={() => setDialog('movement')}>Lançar</Button>
          </Stack>
        }
      />
      <Stack spacing={2}>
        <Grid container spacing={2}>
          {(rows.length ? rows : []).map((s) => (
            <Grid key={s.id} size={{ xs: 12, md: 6 }}>
              <StockCard stock={s} onSaved={() => stock.refetch()} />
            </Grid>
          ))}
          {rows.length === 0 && (
            <Grid size={12}>
              <Alert severity="info">Sem saldo lançado para este item.</Alert>
            </Grid>
          )}
        </Grid>

        {(okData(lots.data) ?? []).length > 0 && (
          <Card>
            <CardContent>
              <Typography variant="subtitle1" gutterBottom>Lotes (saem primeiro os que vencem antes)</Typography>
              {(okData(lots.data) ?? []).filter((l) => l.quantity > 0).map((l) => (
                <Stack key={l.id} direction="row" spacing={1} sx={{ py: 0.5, alignItems: 'center' }}>
                  <Typography sx={{ flex: 1 }}>{l.number} · {locationName(l.locationId)}</Typography>
                  {l.expiresOn && <Typography variant="body2" color="text.secondary">vence {formatDate(l.expiresOn)}</Typography>}
                  <Typography variant="body2">{formatQuantity(l.quantity, item.unit)}</Typography>
                </Stack>
              ))}
            </CardContent>
          </Card>
        )}

        <Typography variant="subtitle1">Movimentações (kardex)</Typography>
        <ResponsiveList
          rows={okData(kardex.data)?.items ?? []}
          getRowId={(r) => r.id}
          loading={kardex.isLoading}
          error={kardex.isError}
          rowCount={okData(kardex.data)?.totalCount ?? 0}
          pagination={pagination}
          onPaginationChange={setPagination}
          columns={[
            { field: 'occurredAt', headerName: 'Data', flex: 1, mobile: 'subtitle', render: (r) => formatDateTime(r.occurredAt) },
            { field: 'kind', headerName: 'Tipo', flex: 1, mobile: 'title', render: (r) => MOVEMENT_LABELS[r.kind] ?? r.kind },
            { field: 'quantity', headerName: 'Qtd.', flex: 1, mobile: 'trailing', render: (r) => `${r.quantity > 0 ? '+' : ''}${formatQuantity(r.quantity, item.unit)}` },
            { field: 'balanceAfter', headerName: 'Saldo', flex: 1, mobile: 'hidden', render: (r) => formatQuantity(r.balanceAfter, item.unit) },
            { field: 'unitCost', headerName: 'Custo', flex: 1, mobile: 'hidden', render: (r) => formatMoney(r.unitCost) },
            { field: 'locationId', headerName: 'Local', flex: 1, mobile: 'hidden', render: (r) => locationName(r.locationId) },
            { field: 'reason', headerName: 'Observação', flex: 2, mobile: 'meta', render: (r) => [r.reason, r.lotNumber && `lote ${r.lotNumber}`, r.serial].filter(Boolean).join(' · ') },
          ]}
        />
      </Stack>
      <MovementDialog open={dialog === 'movement'} onClose={() => setDialog(null)} onDone={refresh} locations={locations} initialItem={picked} />
      <TransferDialog open={dialog === 'transfer'} onClose={() => setDialog(null)} onDone={refresh} locations={locations} initialItem={picked} />
    </PageContainer>
  );
}

function StockCard({ stock, onSaved }: { stock: StockItemDto; onSaved: () => void }) {
  const [min, setMin] = useState<number | null>(stock.minimum);
  const [max, setMax] = useState<number | null>(stock.maximum);
  const [bin, setBin] = useState(stock.bin ?? '');
  const [message, setMessage] = useState<{ ok: boolean; text: string } | null>(null);
  useEffect(() => {
    setMin(stock.minimum);
    setMax(stock.maximum);
    setBin(stock.bin ?? '');
  }, [stock]);

  const save = async () => {
    try {
      await setStockLimits({ itemId: stock.itemId, variantId: stock.variantId, locationId: stock.locationId, minimum: min, maximum: max, bin: bin || null });
      setMessage({ ok: true, text: 'Salvo.' });
      onSaved();
    } catch (e) {
      setMessage({ ok: false, text: e instanceof ApiError ? e.message : 'Não foi possível salvar.' });
    }
  };

  return (
    <Card>
      <CardContent>
        <Stack direction="row" sx={{ alignItems: 'center', mb: 1 }} spacing={1}>
          <Typography variant="subtitle1" sx={{ flex: 1 }}>{stock.locationName}</Typography>
          {stock.belowMinimum && <StatusChip label="Abaixo do mínimo" tone="warning" />}
        </Stack>
        <Typography variant="h5">{formatQuantity(stock.onHand, stock.unit)}</Typography>
        <Typography variant="body2" color="text.secondary" gutterBottom>
          Disponível {formatQuantity(stock.available, stock.unit)} · reservado {formatQuantity(stock.reserved, stock.unit)} · custo médio {formatMoney(stock.averageCost)}
        </Typography>
        <Grid container spacing={1} sx={{ mt: 1 }}>
          <Grid size={{ xs: 6, sm: 3 }}><QuantityField label="Mínimo" value={min} onChange={setMin} decimals={3} /></Grid>
          <Grid size={{ xs: 6, sm: 3 }}><QuantityField label="Máximo" value={max} onChange={setMax} decimals={3} /></Grid>
          <Grid size={{ xs: 12, sm: 6 }}><TextField label="Localização" value={bin} onChange={(e) => setBin(e.target.value)} placeholder="Rua 3 / Prateleira B" /></Grid>
        </Grid>
        <Stack direction="row" spacing={1} sx={{ mt: 1, alignItems: 'center' }}>
          <Button size="small" onClick={save}>Salvar limites</Button>
          {message && <Typography variant="caption" color={message.ok ? 'success.main' : 'error'}>{message.text}</Typography>}
        </Stack>
      </CardContent>
    </Card>
  );
}
