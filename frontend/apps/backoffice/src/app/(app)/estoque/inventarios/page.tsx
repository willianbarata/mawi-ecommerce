'use client';

import Alert from '@mui/material/Alert';
import Button from '@mui/material/Button';
import FormControlLabel from '@mui/material/FormControlLabel';
import MenuItem from '@mui/material/MenuItem';
import Stack from '@mui/material/Stack';
import Switch from '@mui/material/Switch';
import TextField from '@mui/material/TextField';
import { ApiError, okData, openInventoryCount, useListInventoryCounts, useListStockLocations } from '@orbe/api-client';
import { EmptyState, PageContainer, PageHeader, ResponsiveDialog, ResponsiveList, StatusChip } from '@orbe/ui';
import { useRouter } from 'next/navigation';
import { useState } from 'react';
import { InventoryNav } from '@/features/inventory/InventoryNav';
import { COUNT_STATUS } from '@/features/inventory/labels';

/** Inventários (contagens) por local. CA-INV-03: ajuste só depois da aprovação. */
export default function InventariosPage() {
  const router = useRouter();
  const query = useListInventoryCounts();
  const locations = okData(useListStockLocations({ includeInactive: false }).data) ?? [];
  const [open, setOpen] = useState(false);
  const [name, setName] = useState('');
  const [locationId, setLocationId] = useState('');
  const [blind, setBlind] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const locationName = (id: string) => locations.find((l) => l.id === id)?.name ?? '-';

  const create = async () => {
    setError(null);
    try {
      const id = okData(await openInventoryCount({ locationId: locationId || null, name: name || null, blind, itemIds: null }));
      if (id) router.push(`/estoque/inventarios/${id}`);
    } catch (e) {
      setError(e instanceof ApiError ? e.message : 'Não foi possível abrir o inventário.');
    }
  };

  return (
    <PageContainer>
      <PageHeader title="Estoque" actions={<Button variant="contained" onClick={() => setOpen(true)}>Novo inventário</Button>} />
      <InventoryNav current="inventarios" />
      <ResponsiveList
        rows={okData(query.data) ?? []}
        getRowId={(r) => r.id}
        loading={query.isLoading}
        error={query.isError}
        onRetry={() => query.refetch()}
        onRowClick={(r) => router.push(`/estoque/inventarios/${r.id}`)}
        empty={<EmptyState title="Nenhum inventário" description="Abra um inventário e conte pelo celular, com leitor ou digitando. O estoque só é ajustado quando você aprovar." action={<Button variant="contained" onClick={() => setOpen(true)}>Novo inventário</Button>} />}
        columns={[
          { field: 'name', headerName: 'Inventário', flex: 2, mobile: 'title' },
          { field: 'locationId', headerName: 'Local', flex: 1, mobile: 'subtitle', render: (r) => locationName(r.locationId) },
          { field: 'countedLines', headerName: 'Contados', flex: 1, mobile: 'trailing', render: (r) => `${r.countedLines}/${r.lines}` },
          { field: 'status', headerName: 'Situação', flex: 1, mobile: 'meta', render: (r) => <StatusChip label={COUNT_STATUS[r.status]?.label ?? r.status} tone={COUNT_STATUS[r.status]?.tone ?? 'neutral'} /> },
        ]}
      />
      <ResponsiveDialog open={open} title="Novo inventário" onClose={() => setOpen(false)} actions={<><Button onClick={() => setOpen(false)}>Cancelar</Button><Button variant="contained" onClick={create}>Abrir</Button></>}>
        <Stack spacing={2} sx={{ pt: 1 }}>
          <TextField label="Nome" value={name} onChange={(e) => setName(e.target.value)} placeholder="Ex.: Balanço de dezembro" autoFocus />
          {locations.length > 1 && (
            <TextField select label="Local" value={locationId} onChange={(e) => setLocationId(e.target.value)}>
              <MenuItem value="">Local padrão</MenuItem>
              {locations.map((l) => <MenuItem key={l.id} value={l.id}>{l.name}</MenuItem>)}
            </TextField>
          )}
          <FormControlLabel control={<Switch checked={blind} onChange={(e) => setBlind(e.target.checked)} />} label="Contagem cega (quem conta não vê o saldo do sistema)" />
          {error && <Alert severity="error">{error}</Alert>}
        </Stack>
      </ResponsiveDialog>
    </PageContainer>
  );
}
