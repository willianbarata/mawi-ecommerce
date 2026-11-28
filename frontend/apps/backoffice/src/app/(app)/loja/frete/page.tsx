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
import {
  createShippingRule,
  deleteShippingRule,
  getListShippingRulesQueryKey,
  okData,
  updateShippingRule,
  useListShippingRules,
  type ShippingRuleDto,
} from '@orbe/api-client';
import { CepField, EmptyState, LoadingSkeleton, MoneyField, PageContainer, PageHeader, ResponsiveDialog, ResponsiveList, StatusChip } from '@orbe/ui';
import { formatMoney } from '@orbe/utils';
import { useQueryClient } from '@tanstack/react-query';
import { useTranslations } from 'next-intl';
import { useRouter } from 'next/navigation';
import { useEffect, useState } from 'react';
import { apiMessage, useStore } from '@/features/storefront/store';

const TYPES = ['PostalCodeRange', 'Neighborhood', 'FixedRadius', 'FreeAboveAmount', 'StorePickup'] as const;
type Draft = Omit<ShippingRuleDto, 'id' | 'storefrontId'> & { id: string | null };
const EMPTY: Draft = { id: null, name: '', type: 'PostalCodeRange', price: 0, estimatedDays: 3, startPostalCode: null, endPostalCode: null, neighborhood: null, maxRadiusKm: null, minOrderAmount: null, additionalPerKm: null, isActive: true };

const digits = (v: string | null) => (v ?? '').replace(/\D/g, '');

/** Regras de frete da loja (F4-FE-11): CEP, bairro, raio, frete grátis acima de um valor e retirada. O valor cobrado sai daqui, no servidor. */
export default function LojaFretePage() {
  const t = useTranslations('storeAdmin');
  const router = useRouter();
  const { store, loading } = useStore();
  const query = useListShippingRules({ storefrontId: store?.id ?? '' }, { query: { enabled: !!store } });
  const rules = okData(query.data) ?? [];
  const [editing, setEditing] = useState<Draft | null>(null);

  useEffect(() => {
    if (store === null) router.replace('/loja/dados');
  }, [store, router]);

  if (loading || !store) return <PageContainer><LoadingSkeleton /></PageContainer>;

  const summary = (r: ShippingRuleDto) => {
    const price = r.type === 'FreeAboveAmount' || r.price === 0 ? t('shipping.free') : formatMoney(r.price);
    const days = r.estimatedDays === 0 ? t('shipping.sameDay') : t('shipping.daysValue', { days: r.estimatedDays });
    return `${t(`shipping.types.${r.type as 'PostalCodeRange'}`)} · ${price} · ${days}`;
  };

  return (
    <PageContainer>
      <PageHeader title={t('sections.shipping')} onBack={() => router.push('/loja')} actions={<Button variant="contained" startIcon={<AddIcon />} onClick={() => setEditing({ ...EMPTY })}>{t('shipping.new')}</Button>} />
      <ResponsiveList
        rows={rules}
        getRowId={(r) => r.id}
        loading={query.isLoading}
        error={query.isError}
        onRetry={() => query.refetch()}
        onRowClick={(r) => setEditing({ ...r })}
        empty={<EmptyState title={t('shipping.empty')} description={t('shipping.emptyHint')} action={<Button variant="contained" onClick={() => setEditing({ ...EMPTY })}>{t('shipping.new')}</Button>} />}
        columns={[
          { field: 'name', headerName: t('shipping.name'), flex: 1.5, mobile: 'title' },
          { field: 'type', headerName: t('shipping.type'), flex: 2.5, mobile: 'subtitle', render: summary },
          { field: 'isActive', headerName: '', flex: 0.8, mobile: 'meta', render: (r) => <StatusChip label={r.isActive ? t('active') : t('inactive')} tone={r.isActive ? 'success' : 'neutral'} /> },
        ]}
      />
      {editing && <RuleDialog storefrontId={store.id} draft={editing} onClose={() => setEditing(null)} />}
    </PageContainer>
  );
}

function RuleDialog({ storefrontId, draft, onClose }: { storefrontId: string; draft: Draft; onClose: () => void }) {
  const t = useTranslations('storeAdmin');
  const queryClient = useQueryClient();
  const [d, setD] = useState<Draft>(draft);
  const [failure, setFailure] = useState<string | null>(null);
  const set = (patch: Partial<Draft>) => setD((x) => ({ ...x, ...patch }));

  const valid =
    d.name.trim().length > 0 &&
    (d.type !== 'PostalCodeRange' || (digits(d.startPostalCode).length === 8 && digits(d.endPostalCode).length === 8 && digits(d.startPostalCode) <= digits(d.endPostalCode))) &&
    (d.type !== 'Neighborhood' || !!d.neighborhood?.trim()) &&
    (d.type !== 'FixedRadius' || (d.maxRadiusKm ?? 0) > 0) &&
    (d.type !== 'FreeAboveAmount' || (d.minOrderAmount ?? 0) > 0);

  const done = async () => {
    await queryClient.invalidateQueries({ queryKey: getListShippingRulesQueryKey({ storefrontId }) });
    onClose();
  };

  const save = async () => {
    setFailure(null);
    const body = {
      name: d.name.trim(),
      type: d.type,
      price: d.type === 'FreeAboveAmount' ? 0 : d.price,
      estimatedDays: d.estimatedDays,
      startPostalCode: d.type === 'PostalCodeRange' ? digits(d.startPostalCode) : null,
      endPostalCode: d.type === 'PostalCodeRange' ? digits(d.endPostalCode) : null,
      neighborhood: d.type === 'Neighborhood' ? d.neighborhood?.trim() ?? null : null,
      maxRadiusKm: d.type === 'FixedRadius' ? d.maxRadiusKm : null,
      additionalPerKm: d.type === 'FixedRadius' ? d.additionalPerKm : null,
      minOrderAmount: d.type === 'FreeAboveAmount' || d.minOrderAmount ? d.minOrderAmount : null,
    };
    try {
      if (d.id) await updateShippingRule(d.id, { ...body, isActive: d.isActive });
      else await createShippingRule({ storefrontId, ...body });
      await done();
    } catch (e) {
      setFailure(apiMessage(e, t('saveError')));
    }
  };

  const remove = async () => {
    if (!d.id || !window.confirm(t('confirmDelete', { name: d.name }))) return;
    try {
      await deleteShippingRule(d.id);
      await done();
    } catch (e) {
      setFailure(apiMessage(e, t('saveError')));
    }
  };

  const num = (v: string) => (v === '' ? null : Number(v));

  return (
    <ResponsiveDialog
      open
      title={d.id ? d.name : t('shipping.new')}
      onClose={onClose}
      actions={
        <>
          {d.id && <Button color="error" onClick={remove} sx={{ mr: 'auto' }}>{t('delete')}</Button>}
          <Button onClick={onClose}>{t('cancel')}</Button>
          <Button variant="contained" onClick={save} disabled={!valid}>{t('save')}</Button>
        </>
      }
    >
      <Stack spacing={2} sx={{ pt: 1, minWidth: { sm: 460 } }}>
        <TextField select label={t('shipping.type')} value={d.type} onChange={(e) => set({ type: e.target.value })}>
          {TYPES.map((type) => <MenuItem key={type} value={type}>{t(`shipping.types.${type}`)}</MenuItem>)}
        </TextField>
        <TextField label={t('shipping.name')} value={d.name} onChange={(e) => set({ name: e.target.value })} required />
        <Grid container spacing={2}>
          {d.type === 'PostalCodeRange' && (
            <>
              <Grid size={6}><CepField label={t('shipping.startCep')} value={d.startPostalCode ?? ''} onChange={(v: string) => set({ startPostalCode: v })} /></Grid>
              <Grid size={6}><CepField label={t('shipping.endCep')} value={d.endPostalCode ?? ''} onChange={(v: string) => set({ endPostalCode: v })} /></Grid>
            </>
          )}
          {d.type === 'Neighborhood' && <Grid size={12}><TextField label={t('shipping.neighborhood')} value={d.neighborhood ?? ''} onChange={(e) => set({ neighborhood: e.target.value })} fullWidth /></Grid>}
          {d.type === 'FixedRadius' && (
            <>
              <Grid size={6}><TextField type="number" label={t('shipping.radius')} value={d.maxRadiusKm ?? ''} onChange={(e) => set({ maxRadiusKm: num(e.target.value) })} fullWidth /></Grid>
              <Grid size={6}><MoneyField label={t('shipping.perKm')} value={d.additionalPerKm ?? 0} onChange={(v) => set({ additionalPerKm: v || null })} /></Grid>
            </>
          )}
          {d.type !== 'FreeAboveAmount' && <Grid size={6}><MoneyField label={t('shipping.price')} value={d.price} onChange={(v) => set({ price: v })} /></Grid>}
          <Grid size={6}><MoneyField label={t('shipping.minOrder')} value={d.minOrderAmount ?? 0} onChange={(v) => set({ minOrderAmount: v || null })} /></Grid>
          <Grid size={6}><TextField type="number" label={t('shipping.days')} value={d.estimatedDays} onChange={(e) => set({ estimatedDays: Math.max(0, Number(e.target.value) || 0) })} fullWidth /></Grid>
        </Grid>
        {d.id && <FormControlLabel control={<Switch checked={d.isActive} onChange={(e) => set({ isActive: e.target.checked })} />} label={t('active')} />}
        {failure && <Alert severity="error">{failure}</Alert>}
      </Stack>
    </ResponsiveDialog>
  );
}
