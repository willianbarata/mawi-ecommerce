'use client';

import Alert from '@mui/material/Alert';
import Button from '@mui/material/Button';
import Card from '@mui/material/Card';
import CardContent from '@mui/material/CardContent';
import Checkbox from '@mui/material/Checkbox';
import Chip from '@mui/material/Chip';
import FormControlLabel from '@mui/material/FormControlLabel';
import FormGroup from '@mui/material/FormGroup';
import MenuItem from '@mui/material/MenuItem';
import Stack from '@mui/material/Stack';
import Switch from '@mui/material/Switch';
import TextField from '@mui/material/TextField';
import ToggleButton from '@mui/material/ToggleButton';
import ToggleButtonGroup from '@mui/material/ToggleButtonGroup';
import Typography from '@mui/material/Typography';
import { ApiError, createPromotion, okData, updatePromotion, useGetCatalogItem, useGetPromotion, useListCategories } from '@mawi/api-client';
import { DateField, LoadingSkeleton, MoneyField, PageContainer, PageHeader, QuantityField, StickyActionBar } from '@mawi/ui';
import { useParams, useRouter } from 'next/navigation';
import { useEffect, useState } from 'react';
import { CHANNELS } from '@/features/catalog/labels';
import { PROMOTION_KINDS, WEEKDAYS } from '@/features/catalog/pricing';
import { ItemPicker, type PickedItem } from '@/features/inventory/ItemPicker';

const toDate = (iso: string | null) => (iso ? iso.slice(0, 10) : '');

/** Editor de promoção: regra, onde vale (itens, categorias, canais) e quando (vigência, dias, horário). */
export default function PromocaoPage() {
  const { id } = useParams<{ id: string }>();
  const isNew = id === 'novo';
  const router = useRouter();
  const existing = okData(useGetPromotion(id, { query: { enabled: !isNew } }).data);
  const categories = okData(useListCategories().data) ?? [];
  const [name, setName] = useState('');
  const [kind, setKind] = useState('Percent');
  const [value, setValue] = useState<number | null>(10);
  const [buy, setBuy] = useState<number | null>(3);
  const [pay, setPay] = useState<number | null>(2);
  const [itemIds, setItemIds] = useState<string[]>([]);
  const [categoryIds, setCategoryIds] = useState<string[]>([]);
  const [channels, setChannels] = useState<string[]>([]);
  const [days, setDays] = useState<number[]>([]);
  const [start, setStart] = useState('');
  const [end, setEnd] = useState('');
  const [from, setFrom] = useState('');
  const [until, setUntil] = useState('');
  const [maxUnits, setMaxUnits] = useState<number | null>(null);
  const [active, setActive] = useState(true);
  const [picked, setPicked] = useState<PickedItem | null>(null);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    if (!existing) return;
    setName(existing.name);
    setKind(existing.kind);
    setValue(existing.value);
    setBuy(existing.buyQuantity ?? 3);
    setPay(existing.payQuantity ?? 2);
    setItemIds(existing.itemIds);
    setCategoryIds(existing.categoryIds);
    setChannels(existing.channels);
    setDays(existing.daysOfWeek);
    setStart(existing.startTime?.slice(0, 5) ?? '');
    setEnd(existing.endTime?.slice(0, 5) ?? '');
    setFrom(toDate(existing.validFrom));
    setUntil(toDate(existing.validUntil));
    setMaxUnits(existing.maxUnitsPerOrder);
    setActive(existing.isActive);
  }, [existing]);

  if (!isNew && !existing) return <PageContainer><LoadingSkeleton /></PageContainer>;

  const save = async () => {
    setError(null);
    const body = {
      id: null,
      name,
      kind,
      value: kind === 'BuyXPayY' || kind === 'FreeShipping' ? 0 : value ?? 0,
      buyQuantity: kind === 'BuyXPayY' ? buy : null,
      payQuantity: kind === 'BuyXPayY' ? pay : null,
      itemIds,
      categoryIds,
      channels,
      daysOfWeek: days,
      startTime: start ? `${start}:00` : null,
      endTime: end ? `${end}:00` : null,
      validFrom: from ? `${from}T00:00:00-03:00` : null,
      validUntil: until ? `${until}T23:59:59-03:00` : null,
      maxUnitsPerOrder: maxUnits,
      isActive: active,
    };
    try {
      if (isNew) await createPromotion(body);
      else await updatePromotion(id, { ...body, id });
      router.push('/catalogo/promocoes');
    } catch (e) {
      setError(e instanceof ApiError ? Object.values(e.fieldErrors)[0] ?? e.message : 'Não foi possível salvar.');
    }
  };

  const toggle = <T,>(list: T[], v: T) => (list.includes(v) ? list.filter((x) => x !== v) : [...list, v]);

  return (
    <PageContainer maxWidth="md">
      <PageHeader title={isNew ? 'Nova promoção' : name} onBack={() => router.push('/catalogo/promocoes')} />
      <Stack spacing={2} sx={{ pb: 10 }}>
        <Card>
          <CardContent>
            <Stack spacing={2}>
              <TextField label="Nome da promoção" value={name} onChange={(e) => setName(e.target.value)} placeholder="Ex.: Leve 3 pague 2 em cervejas" required />
              <TextField select label="Tipo" value={kind} onChange={(e) => setKind(e.target.value)}>
                {Object.entries(PROMOTION_KINDS).map(([k, v]) => <MenuItem key={k} value={k}>{v}</MenuItem>)}
              </TextField>
              {kind === 'Percent' && <QuantityField label="Desconto (%)" value={value} onChange={setValue} decimals={2} />}
              {(kind === 'Amount' || kind === 'FixedPrice') && <MoneyField label={kind === 'Amount' ? 'Desconto por unidade' : 'Preço promocional'} value={value} onChange={setValue} />}
              {kind === 'BuyXPayY' && (
                <Stack direction="row" spacing={2}>
                  <QuantityField label="Leve" value={buy} onChange={setBuy} />
                  <QuantityField label="Pague" value={pay} onChange={setPay} />
                </Stack>
              )}
              <FormControlLabel control={<Switch checked={active} onChange={(e) => setActive(e.target.checked)} />} label="Promoção ativa" />
            </Stack>
          </CardContent>
        </Card>

        <Card>
          <CardContent>
            <Stack spacing={2}>
              <Typography variant="subtitle1">Onde vale</Typography>
              <Typography variant="body2" color="text.secondary">Sem itens nem categorias, vale para todo o catálogo.</Typography>
              <TextField select label="Categorias" value={categoryIds} onChange={(e) => setCategoryIds(typeof e.target.value === 'string' ? e.target.value.split(',') : (e.target.value as string[]))} slotProps={{ select: { multiple: true } }}>
                {categories.map((c) => <MenuItem key={c.id} value={c.id}>{c.name}</MenuItem>)}
              </TextField>
              <ItemPicker value={picked} onChange={(item) => { setPicked(null); if (item && !itemIds.includes(item.id)) setItemIds([...itemIds, item.id]); }} label="Adicionar item" />
              <Stack direction="row" spacing={1} sx={{ flexWrap: 'wrap', gap: 1 }}>
                {itemIds.map((itemId) => <ItemChip key={itemId} itemId={itemId} onDelete={() => setItemIds(itemIds.filter((x) => x !== itemId))} />)}
              </Stack>
              <FormGroup row>
                {Object.entries(CHANNELS).map(([k, v]) => (
                  <FormControlLabel key={k} control={<Checkbox checked={channels.includes(k)} onChange={() => setChannels(toggle(channels, k))} />} label={v} />
                ))}
              </FormGroup>
              <Typography variant="caption" color="text.secondary">Nenhum canal marcado = todos os canais.</Typography>
            </Stack>
          </CardContent>
        </Card>

        <Card>
          <CardContent>
            <Stack spacing={2}>
              <Typography variant="subtitle1">Quando vale</Typography>
              <ToggleButtonGroup value={days} onChange={(_, v: number[]) => setDays(v)} size="small" sx={{ flexWrap: 'wrap' }} aria-label="Dias da semana">
                {WEEKDAYS.map((d, i) => <ToggleButton key={d} value={i}>{d}</ToggleButton>)}
              </ToggleButtonGroup>
              <Stack direction="row" spacing={2}>
                <TextField label="Das" type="time" value={start} onChange={(e) => setStart(e.target.value)} slotProps={{ inputLabel: { shrink: true } }} />
                <TextField label="Até" type="time" value={end} onChange={(e) => setEnd(e.target.value)} slotProps={{ inputLabel: { shrink: true } }} helperText="Pode passar da meia-noite" />
              </Stack>
              <Stack direction={{ xs: 'column', sm: 'row' }} spacing={2}>
                <DateField label="Começa em" value={from} onChange={setFrom} />
                <DateField label="Termina em" value={until} onChange={setUntil} />
              </Stack>
              <QuantityField label="Limite de unidades com desconto por pedido" value={maxUnits} onChange={setMaxUnits} />
            </Stack>
          </CardContent>
        </Card>
        {error && <Alert severity="error">{error}</Alert>}
      </Stack>
      <StickyActionBar>
        <Button variant="contained" onClick={save} disabled={!name.trim()}>Salvar promoção</Button>
      </StickyActionBar>
    </PageContainer>
  );
}

function ItemChip({ itemId, onDelete }: { itemId: string; onDelete: () => void }) {
  const item = okData(useGetCatalogItem(itemId).data);
  return <Chip label={item?.name ?? '…'} onDelete={onDelete} />;
}
