'use client';

import Alert from '@mui/material/Alert';
import Button from '@mui/material/Button';
import Card from '@mui/material/Card';
import CardContent from '@mui/material/CardContent';
import FormControlLabel from '@mui/material/FormControlLabel';
import IconButton from '@mui/material/IconButton';
import MenuItem from '@mui/material/MenuItem';
import Stack from '@mui/material/Stack';
import Switch from '@mui/material/Switch';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import DeleteOutlineIcon from '@mui/icons-material/DeleteOutline';
import { ApiError, createPriceList, okData, updatePriceList, useGetCatalogItem, useGetPriceList, type PriceListEntryDto } from '@orbe/api-client';
import { DateField, LoadingSkeleton, MoneyField, PageContainer, PageHeader, QuantityField, StickyActionBar } from '@orbe/ui';
import { formatMoney } from '@orbe/utils';
import { useParams, useRouter } from 'next/navigation';
import { useEffect, useState } from 'react';
import { CHANNELS } from '@/features/catalog/labels';
import { ItemPicker, type PickedItem } from '@/features/inventory/ItemPicker';

type Scope = 'all' | 'tag' | 'channel';

const toDate = (iso: string | null) => (iso ? iso.slice(0, 10) : '');

/** Editor da tabela de preço: para quem vale, vigência e preço por item (com faixas por quantidade). */
export default function PrecoTabelaPage() {
  const { id } = useParams<{ id: string }>();
  const isNew = id === 'novo';
  const router = useRouter();
  const query = useGetPriceList(id, { query: { enabled: !isNew } });
  const existing = okData(query.data);
  const [name, setName] = useState('');
  const [scope, setScope] = useState<Scope>('all');
  const [tag, setTag] = useState('');
  const [channel, setChannel] = useState('ecommerce');
  const [from, setFrom] = useState('');
  const [until, setUntil] = useState('');
  const [active, setActive] = useState(true);
  const [entries, setEntries] = useState<PriceListEntryDto[]>([]);
  const [picked, setPicked] = useState<PickedItem | null>(null);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    if (!existing) return;
    setName(existing.name);
    setScope(existing.customerTag ? 'tag' : existing.channel ? 'channel' : 'all');
    setTag(existing.customerTag ?? '');
    setChannel(existing.channel ?? 'ecommerce');
    setFrom(toDate(existing.validFrom));
    setUntil(toDate(existing.validUntil));
    setActive(existing.isActive);
    setEntries(existing.entries);
  }, [existing]);

  if (!isNew && !existing) return <PageContainer><LoadingSkeleton /></PageContainer>;

  const addItem = (item: PickedItem | null) => {
    setPicked(null);
    if (!item) return;
    setEntries((list) => [...list, { itemId: item.id, variantId: null, minQuantity: list.some((e) => e.itemId === item.id) ? 10 : 1, price: item.price ?? 0 }]);
  };

  const change = (index: number, patch: Partial<PriceListEntryDto>) => setEntries((list) => list.map((e, i) => (i === index ? { ...e, ...patch } : e)));

  const save = async () => {
    setError(null);
    const body = {
      id: null,
      name,
      customerId: existing?.customerId ?? null,
      customerTag: scope === 'tag' ? tag : null,
      channel: scope === 'channel' ? channel : null,
      establishmentId: existing?.establishmentId ?? null,
      validFrom: from ? `${from}T00:00:00-03:00` : null,
      validUntil: until ? `${until}T23:59:59-03:00` : null,
      entries,
      isActive: active,
    };
    try {
      if (isNew) await createPriceList(body);
      else await updatePriceList(id, { ...body, id });
      router.push('/catalogo/precos');
    } catch (e) {
      setError(e instanceof ApiError ? Object.values(e.fieldErrors)[0] ?? e.message : 'Não foi possível salvar.');
    }
  };

  return (
    <PageContainer maxWidth="md">
      <PageHeader title={isNew ? 'Nova tabela de preço' : name} onBack={() => router.push('/catalogo/precos')} />
      <Stack spacing={2} sx={{ pb: 10 }}>
        <Card>
          <CardContent>
            <Stack spacing={2}>
              <TextField label="Nome da tabela" value={name} onChange={(e) => setName(e.target.value)} placeholder="Ex.: Revenda, Atacado, Loja online" required />
              <TextField select label="Vale para" value={scope} onChange={(e) => setScope(e.target.value as Scope)}>
                <MenuItem value="all">Todos os clientes e canais</MenuItem>
                <MenuItem value="tag">Clientes com uma etiqueta</MenuItem>
                <MenuItem value="channel">Um canal de venda</MenuItem>
              </TextField>
              {scope === 'tag' && <TextField label="Etiqueta do cliente" value={tag} onChange={(e) => setTag(e.target.value)} helperText="Use a mesma etiqueta da ficha do cliente (ex.: revenda)." />}
              {scope === 'channel' && (
                <TextField select label="Canal" value={channel} onChange={(e) => setChannel(e.target.value)}>
                  {Object.entries(CHANNELS).map(([k, v]) => <MenuItem key={k} value={k}>{v}</MenuItem>)}
                </TextField>
              )}
              <Stack direction={{ xs: 'column', sm: 'row' }} spacing={2}>
                <DateField label="Vale a partir de" value={from} onChange={setFrom} />
                <DateField label="Até" value={until} onChange={setUntil} />
              </Stack>
              <FormControlLabel control={<Switch checked={active} onChange={(e) => setActive(e.target.checked)} />} label="Tabela ativa" />
            </Stack>
          </CardContent>
        </Card>

        <Typography variant="subtitle1">Preços</Typography>
        <ItemPicker value={picked} onChange={addItem} label="Adicionar item" />
        {entries.length === 0 && <Typography color="text.secondary">Adicione os itens com preço diferente nesta tabela. Repita o item para criar faixas por quantidade.</Typography>}
        {entries.map((e, i) => (
          <EntryRow key={`${e.itemId}-${i}`} entry={e} onChange={(patch) => change(i, patch)} onRemove={() => setEntries((list) => list.filter((_, j) => j !== i))} />
        ))}
        {error && <Alert severity="error">{error}</Alert>}
      </Stack>
      <StickyActionBar>
        <Button variant="contained" onClick={save} disabled={!name.trim() || (scope === 'tag' && !tag.trim())}>Salvar tabela</Button>
      </StickyActionBar>
    </PageContainer>
  );
}

function EntryRow({ entry, onChange, onRemove }: { entry: PriceListEntryDto; onChange: (patch: Partial<PriceListEntryDto>) => void; onRemove: () => void }) {
  const item = okData(useGetCatalogItem(entry.itemId).data);
  return (
    <Card variant="outlined">
      <CardContent sx={{ display: 'flex', flexDirection: { xs: 'column', sm: 'row' }, gap: 1.5, alignItems: { sm: 'center' } }}>
        <Stack sx={{ flex: 2 }}>
          <Typography variant="subtitle2">{item?.name ?? '…'}</Typography>
          {item && <Typography variant="caption" color="text.secondary">Preço normal {formatMoney(item.price)}</Typography>}
        </Stack>
        <QuantityField label="A partir de" value={entry.minQuantity} onChange={(v) => onChange({ minQuantity: v ?? 1 })} decimals={3} sx={{ flex: 1 }} />
        <MoneyField label="Preço" value={entry.price} onChange={(v) => onChange({ price: v })} sx={{ flex: 1 }} />
        <IconButton aria-label="Remover preço" onClick={onRemove}><DeleteOutlineIcon /></IconButton>
      </CardContent>
    </Card>
  );
}
