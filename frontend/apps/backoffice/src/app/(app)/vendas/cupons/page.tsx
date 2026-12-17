'use client';

import Alert from '@mui/material/Alert';
import Button from '@mui/material/Button';
import FormControlLabel from '@mui/material/FormControlLabel';
import Grid from '@mui/material/Grid';
import MenuItem from '@mui/material/MenuItem';
import Stack from '@mui/material/Stack';
import Switch from '@mui/material/Switch';
import TextField from '@mui/material/TextField';
import AddIcon from '@mui/icons-material/Add';
import { ApiError, createCoupon, getListCouponsQueryKey, okData, updateCoupon, useListCoupons, type CouponDto } from '@mawi/api-client';
import { EmptyState, MoneyField, PageContainer, PageHeader, QuantityField, ResponsiveDialog, ResponsiveList, StatusChip } from '@mawi/ui';
import { formatMoney } from '@mawi/utils';
import { useQueryClient } from '@tanstack/react-query';
import { useRouter } from 'next/navigation';
import { useState } from 'react';
import { CHANNELS } from '@/features/catalog/labels';
import { couponRule } from '@/features/sales/labels';

type Draft = { id: string | null; code: string; description: string; kind: string; value: number; minimumOrder: number; maxDiscount: number; maxUses: number | null; maxUsesPerCustomer: number | null; firstPurchaseOnly: boolean; validUntil: string; channels: string[]; isActive: boolean };

const EMPTY: Draft = { id: null, code: '', description: '', kind: 'Percent', value: 10, minimumOrder: 0, maxDiscount: 0, maxUses: null, maxUsesPerCustomer: 1, firstPurchaseOnly: false, validUntil: '', channels: [], isActive: true };

/** Cupons (F3-BE-03): percentual, valor ou frete grátis, com mínimo, limites, primeira compra, validade e canais. */
export default function CuponsPage() {
  const router = useRouter();
  const query = useListCoupons();
  const coupons = okData(query.data) ?? [];
  const [editing, setEditing] = useState<Draft | null>(null);

  const open = (c?: CouponDto) =>
    setEditing(c ? {
      id: c.id, code: c.code, description: c.description ?? '', kind: c.kind, value: c.value, minimumOrder: c.minimumOrder ?? 0, maxDiscount: c.maxDiscount ?? 0, maxUses: c.maxUses ?? null,
      maxUsesPerCustomer: c.maxUsesPerCustomer ?? null, firstPurchaseOnly: c.firstPurchaseOnly, validUntil: c.validUntil?.slice(0, 10) ?? '', channels: c.channels, isActive: c.isActive,
    } : { ...EMPTY });

  return (
    <PageContainer>
      <PageHeader title="Cupons" subtitle="O uso conta quando o pedido é finalizado." onBack={() => router.push('/vendas')} actions={<Button variant="contained" startIcon={<AddIcon />} onClick={() => open()}>Novo cupom</Button>} />
      <ResponsiveList
        rows={coupons}
        getRowId={(r) => r.id}
        loading={query.isLoading}
        error={query.isError}
        onRetry={() => query.refetch()}
        onRowClick={(r) => open(r)}
        empty={<EmptyState title="Nenhum cupom" description="Ex.: BEMVINDO10 (10% na primeira compra), FRETEGRATIS acima de R$ 150." action={<Button variant="contained" onClick={() => open()}>Novo cupom</Button>} />}
        columns={[
          { field: 'code', headerName: 'Código', flex: 1, mobile: 'title' },
          { field: 'kind', headerName: 'Regra', flex: 2, mobile: 'subtitle', render: (r) => couponRule(r, formatMoney) },
          { field: 'uses', headerName: 'Usos', flex: 0.6, mobile: 'meta', render: (r) => (r.maxUses ? `${r.uses}/${r.maxUses}` : String(r.uses)) },
          { field: 'isActive', headerName: 'Situação', flex: 0.8, mobile: 'meta', render: (r) => <StatusChip label={r.isActive ? 'Ativo' : 'Pausado'} tone={r.isActive ? 'success' : 'neutral'} /> },
        ]}
      />
      {editing && <CouponDialog draft={editing} onClose={() => setEditing(null)} />}
    </PageContainer>
  );
}

function CouponDialog({ draft, onClose }: { draft: Draft; onClose: () => void }) {
  const queryClient = useQueryClient();
  const [d, setD] = useState<Draft>(draft);
  const [error, setError] = useState<string | null>(null);
  const set = (patch: Partial<Draft>) => setD((x) => ({ ...x, ...patch }));

  const save = async () => {
    setError(null);
    const body = {
      id: d.id, code: d.code, kind: d.kind, value: d.kind === 'FreeShipping' ? 0 : d.value, description: d.description || null,
      minimumOrder: d.minimumOrder || null, maxDiscount: d.kind === 'Percent' && d.maxDiscount ? d.maxDiscount : null, maxUses: d.maxUses || null,
      maxUsesPerCustomer: d.maxUsesPerCustomer || null, firstPurchaseOnly: d.firstPurchaseOnly,
      validUntil: d.validUntil ? `${d.validUntil}T23:59:59-03:00` : null, channels: d.channels, isActive: d.isActive,
    };
    try {
      if (d.id) await updateCoupon(d.id, body);
      else await createCoupon(body);
      await queryClient.invalidateQueries({ queryKey: getListCouponsQueryKey() });
      onClose();
    } catch (e) {
      setError(e instanceof ApiError ? e.message : 'Não foi possível salvar o cupom.');
    }
  };

  return (
    <ResponsiveDialog open title={d.id ? `Cupom ${d.code}` : 'Novo cupom'} onClose={onClose} actions={<><Button onClick={onClose}>Cancelar</Button><Button variant="contained" onClick={save} disabled={!d.code.trim()}>Salvar</Button></>}>
      <Stack spacing={2} sx={{ pt: 1, minWidth: { sm: 420 } }}>
        <TextField label="Código" value={d.code} onChange={(e) => set({ code: e.target.value.toUpperCase().replace(/[^A-Z0-9]/g, '') })} disabled={!!d.id} helperText="Letras e números, ex.: BEMVINDO10" />
        <TextField label="Descrição (opcional)" value={d.description} onChange={(e) => set({ description: e.target.value })} />
        <Grid container spacing={2}>
          <Grid size={6}>
            <TextField select label="Tipo" value={d.kind} onChange={(e) => set({ kind: e.target.value })}>
              <MenuItem value="Percent">Percentual</MenuItem>
              <MenuItem value="Amount">Valor em reais</MenuItem>
              <MenuItem value="FreeShipping">Frete grátis</MenuItem>
            </TextField>
          </Grid>
          <Grid size={6}>
            {d.kind === 'Percent' && <TextField type="number" label="Desconto (%)" value={d.value} onChange={(e) => set({ value: Number(e.target.value) })} />}
            {d.kind === 'Amount' && <MoneyField label="Desconto (R$)" value={d.value} onChange={(v) => set({ value: v })} />}
          </Grid>
          <Grid size={6}><MoneyField label="Pedido mínimo" value={d.minimumOrder} onChange={(v) => set({ minimumOrder: v })} /></Grid>
          {d.kind === 'Percent' && <Grid size={6}><MoneyField label="Desconto máximo" value={d.maxDiscount} onChange={(v) => set({ maxDiscount: v })} helperText="0 = sem teto" /></Grid>}
          <Grid size={6}><QuantityField label="Limite total de usos" value={d.maxUses} onChange={(v) => set({ maxUses: v })} helperText="Vazio = ilimitado" /></Grid>
          <Grid size={6}><QuantityField label="Usos por cliente" value={d.maxUsesPerCustomer} onChange={(v) => set({ maxUsesPerCustomer: v })} helperText="Vazio = ilimitado" /></Grid>
          <Grid size={6}><TextField type="date" label="Válido até" value={d.validUntil} onChange={(e) => set({ validUntil: e.target.value })} slotProps={{ inputLabel: { shrink: true } }} /></Grid>
          <Grid size={6}>
            <TextField select label="Canais" value={d.channels} onChange={(e) => set({ channels: typeof e.target.value === 'string' ? e.target.value.split(',') : (e.target.value as string[]) })} slotProps={{ select: { multiple: true } }} helperText="Vazio = todos">
              {Object.entries(CHANNELS).filter(([k]) => ['pos', 'ecommerce', 'menu'].includes(k)).map(([k, l]) => <MenuItem key={k} value={k}>{l}</MenuItem>)}
            </TextField>
          </Grid>
        </Grid>
        <FormControlLabel control={<Switch checked={d.firstPurchaseOnly} onChange={(e) => set({ firstPurchaseOnly: e.target.checked })} />} label="Só na primeira compra do cliente" />
        <FormControlLabel control={<Switch checked={d.isActive} onChange={(e) => set({ isActive: e.target.checked })} />} label="Ativo" />
        {error && <Alert severity="error">{error}</Alert>}
      </Stack>
    </ResponsiveDialog>
  );
}
