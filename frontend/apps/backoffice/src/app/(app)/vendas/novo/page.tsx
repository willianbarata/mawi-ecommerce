'use client';

import Alert from '@mui/material/Alert';
import Autocomplete from '@mui/material/Autocomplete';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Card from '@mui/material/Card';
import CardContent from '@mui/material/CardContent';
import Divider from '@mui/material/Divider';
import Grid from '@mui/material/Grid';
import IconButton from '@mui/material/IconButton';
import List from '@mui/material/List';
import ListItem from '@mui/material/ListItem';
import ListItemText from '@mui/material/ListItemText';
import MenuItem from '@mui/material/MenuItem';
import Stack from '@mui/material/Stack';
import TextField from '@mui/material/TextField';
import ToggleButton from '@mui/material/ToggleButton';
import ToggleButtonGroup from '@mui/material/ToggleButtonGroup';
import Typography from '@mui/material/Typography';
import AddIcon from '@mui/icons-material/Add';
import DeleteOutlineIcon from '@mui/icons-material/DeleteOutline';
import RemoveIcon from '@mui/icons-material/Remove';
import {
  ApiError,
  createOrder,
  getCustomer,
  lookupCep,
  okData,
  placeOrder,
  updateOrder,
  useSearchCustomers,
  type CustomerListItemDto,
  type OrderDto,
  type SaveOrderCommand,
} from '@orbe/api-client';
import { MoneyField, PageContainer, PageHeader, StickyActionBar } from '@orbe/ui';
import { formatMoney, formatPhone } from '@orbe/utils';
import { useRouter } from 'next/navigation';
import { useEffect, useMemo, useRef, useState } from 'react';
import { AddressForm, emptyAddress, type AddressValue } from '@/features/customers/ui';
import { ItemPicker, type PickedItem } from '@/features/inventory/ItemPicker';
import { MANUAL_CHANNELS, SERVICE_TYPES } from '@/features/sales/labels';

type Line = { itemId: string; name: string; quantity: number };

/**
 * Pedido manual (F3-FE-03): balcão, telefone ou WhatsApp. O rascunho é gravado no servidor a cada
 * mudança, que devolve os preços do motor (tabela do cliente, promoções) e os totais — nada é calculado aqui.
 */
export default function NovoPedidoPage() {
  const router = useRouter();
  const [channel, setChannel] = useState('Phone');
  const [serviceType, setServiceType] = useState('Takeout');
  const [customer, setCustomer] = useState<CustomerListItemDto | null>(null);
  const [customerName, setCustomerName] = useState('');
  const [customerPhone, setCustomerPhone] = useState('');
  const [lines, setLines] = useState<Line[]>([]);
  const [picked, setPicked] = useState<PickedItem | null>(null);
  const [deliveryFee, setDeliveryFee] = useState(0);
  const [address, setAddress] = useState<AddressValue>(emptyAddress);
  const [discountMode, setDiscountMode] = useState<'percent' | 'amount'>('percent');
  const [discount, setDiscount] = useState(0);
  const [discountReason, setDiscountReason] = useState('');
  const [notes, setNotes] = useState('');
  const [draft, setDraft] = useState<OrderDto | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [saving, setSaving] = useState(false);
  const draftId = useRef<string | null>(null);
  const isDelivery = serviceType === 'Delivery';

  // Endereço padrão do cliente cadastrado já vem preenchido na entrega.
  useEffect(() => {
    if (!customer) return;
    getCustomer(customer.id).then((r) => {
      const c = okData(r);
      const def = c?.addresses.find((a) => a.isDefault) ?? c?.addresses[0];
      if (def) setAddress({ ...emptyAddress, ...def.address, complement: def.address.complement ?? '', reference: def.address.reference ?? '' });
    }).catch(() => undefined);
  }, [customer]);

  const body = useMemo<SaveOrderCommand>(() => ({
    id: null,
    channel,
    serviceType,
    customerId: customer?.id ?? null,
    customerName: customer ? null : customerName || null,
    customerPhone: customer ? null : customerPhone || null,
    lines: lines.map((l) => ({ itemId: l.itemId, variantId: null, quantity: l.quantity })),
    fees: isDelivery && deliveryFee > 0 ? [{ kind: 'Delivery', amount: deliveryFee, description: 'Taxa de entrega' }] : [],
    discountPercent: discountMode === 'percent' && discount > 0 ? discount : null,
    discountAmount: discountMode === 'amount' && discount > 0 ? discount : null,
    discountReason: discount > 0 ? discountReason || null : null,
    notes: notes || null,
    delivery: isDelivery && address.zipCode && address.street ? { ...address, complement: address.complement || null, reference: address.reference || null } : undefined,
  }), [channel, serviceType, customer, customerName, customerPhone, lines, isDelivery, deliveryFee, discountMode, discount, discountReason, notes, address]);

  // Rascunho sincronizado com o servidor (debounce): preços e totais oficiais.
  useEffect(() => {
    if (lines.length === 0) return;
    const t = setTimeout(async () => {
      try {
        const saved = draftId.current ? okData(await updateOrder(draftId.current, body)) : okData(await createOrder(body));
        if (saved) {
          draftId.current = saved.id;
          setDraft(saved);
          setError(null);
        }
      } catch (e) {
        setError(e instanceof ApiError ? e.message : 'Não foi possível calcular o pedido.');
      }
    }, 500);
    return () => clearTimeout(t);
  }, [body, lines.length]);

  const addLine = (item: PickedItem | null) => {
    setPicked(null);
    if (!item) return;
    setLines((current) => {
      const found = current.find((l) => l.itemId === item.id);
      return found ? current.map((l) => (l.itemId === item.id ? { ...l, quantity: l.quantity + 1 } : l)) : [...current, { itemId: item.id, name: item.name, quantity: 1 }];
    });
  };

  const setQty = (itemId: string, quantity: number) =>
    setLines((current) => (quantity <= 0 ? current.filter((l) => l.itemId !== itemId) : current.map((l) => (l.itemId === itemId ? { ...l, quantity } : l))));

  const finish = async () => {
    if (!draftId.current) return;
    setSaving(true);
    setError(null);
    try {
      okData(await updateOrder(draftId.current, body));
      const placed = okData(await placeOrder(draftId.current));
      router.replace(`/vendas/${placed?.id ?? draftId.current}`);
    } catch (e) {
      setError(e instanceof ApiError ? e.message : 'Não foi possível finalizar o pedido.');
      setSaving(false);
    }
  };

  const priced = (itemId: string) => draft?.lines.find((l) => l.itemId === itemId);

  return (
    <PageContainer maxWidth="md">
      <PageHeader title="Novo pedido" onBack={() => router.push('/vendas')} />
      <Stack spacing={3}>
        <Grid container spacing={2}>
          <Grid size={{ xs: 6, sm: 4 }}>
            <TextField select label="Canal" value={channel} onChange={(e) => { setChannel(e.target.value); if (e.target.value === 'Pos') setServiceType('Counter'); }}>
              {Object.entries(MANUAL_CHANNELS).map(([v, l]) => <MenuItem key={v} value={v}>{l}</MenuItem>)}
            </TextField>
          </Grid>
          <Grid size={{ xs: 6, sm: 4 }}>
            <TextField select label="Atendimento" value={serviceType} onChange={(e) => setServiceType(e.target.value)}>
              {['Counter', 'Takeout', 'Delivery', 'DineIn'].map((v) => <MenuItem key={v} value={v}>{SERVICE_TYPES[v]}</MenuItem>)}
            </TextField>
          </Grid>
        </Grid>

        <CustomerSection customer={customer} onCustomer={setCustomer} name={customerName} onName={setCustomerName} phone={customerPhone} onPhone={setCustomerPhone} />

        <Stack spacing={1}>
          <Typography variant="subtitle2">Itens</Typography>
          <ItemPicker value={picked} onChange={addLine} label="Buscar item ou ler o código" includeServices />
          {lines.length > 0 && (
            <Card variant="outlined">
              <List dense disablePadding>
                {lines.map((l) => {
                  const p = priced(l.itemId);
                  return (
                    <ListItem key={l.itemId} divider sx={{ gap: 1, flexWrap: 'wrap' }}>
                      <ListItemText
                        primary={p?.name ?? l.name}
                        secondary={p ? `${formatMoney(p.unitPrice)} cada${p.promotionDiscount > 0 ? ` · promoção −${formatMoney(p.promotionDiscount)}` : ''}` : 'Calculando…'}
                        sx={{ flex: '1 1 180px' }}
                      />
                      <Stack direction="row" sx={{ alignItems: 'center' }}>
                        <IconButton aria-label={`Menos ${l.name}`} onClick={() => setQty(l.itemId, l.quantity - 1)}><RemoveIcon /></IconButton>
                        <Typography sx={{ minWidth: 28, textAlign: 'center' }} aria-label="Quantidade">{l.quantity}</Typography>
                        <IconButton aria-label={`Mais ${l.name}`} onClick={() => setQty(l.itemId, l.quantity + 1)}><AddIcon /></IconButton>
                      </Stack>
                      <Typography sx={{ minWidth: 90, textAlign: 'right', fontWeight: 600 }}>{p ? formatMoney(p.total) : '—'}</Typography>
                      <IconButton aria-label={`Remover ${l.name}`} onClick={() => setQty(l.itemId, 0)}><DeleteOutlineIcon /></IconButton>
                    </ListItem>
                  );
                })}
              </List>
            </Card>
          )}
        </Stack>

        {isDelivery && (
          <Stack spacing={2}>
            <Typography variant="subtitle2">Entrega</Typography>
            <AddressForm value={address} onChange={setAddress} lookup={async (cep) => { try { const r = okData(await lookupCep(cep)); return r ? { street: r.street, district: r.district, city: r.city, state: r.state } : null; } catch { return null; } }} />
            <MoneyField label="Taxa de entrega" value={deliveryFee} onChange={setDeliveryFee} sx={{ maxWidth: 220 }} />
          </Stack>
        )}

        <Stack spacing={1}>
          <Typography variant="subtitle2">Desconto</Typography>
          <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1} sx={{ alignItems: { sm: 'center' } }}>
            <ToggleButtonGroup exclusive size="small" value={discountMode} onChange={(_, v) => v && setDiscountMode(v)}>
              <ToggleButton value="percent">%</ToggleButton>
              <ToggleButton value="amount">R$</ToggleButton>
            </ToggleButtonGroup>
            {discountMode === 'percent' ? (
              <TextField label="Desconto (%)" type="number" value={discount || ''} onChange={(e) => setDiscount(Number(e.target.value))} sx={{ maxWidth: 160 }} slotProps={{ htmlInput: { min: 0, max: 100, inputMode: 'decimal' } }} />
            ) : (
              <MoneyField label="Desconto (R$)" value={discount} onChange={setDiscount} sx={{ maxWidth: 180 }} />
            )}
            {discount > 0 && <TextField label="Motivo do desconto" value={discountReason} onChange={(e) => setDiscountReason(e.target.value)} required />}
          </Stack>
          <Typography variant="caption" color="text.secondary">Acima de 10% precisa de um usuário com permissão de supervisor.</Typography>
        </Stack>

        <TextField label="Observações" value={notes} onChange={(e) => setNotes(e.target.value)} multiline minRows={2} placeholder="Ex.: sem cebola, troco para R$ 100, entregar na portaria" />

        {draft && (
          <Card variant="outlined">
            <CardContent>
              <Stack spacing={0.5}>
                <Row label="Itens" value={formatMoney(draft.subtotal)} />
                {draft.promotionDiscounts > 0 && <Row label="Promoções" value={`−${formatMoney(draft.promotionDiscounts)}`} />}
                {draft.discountAmount > 0 && <Row label="Desconto" value={`−${formatMoney(draft.discountAmount)}`} />}
                {draft.feesTotal > 0 && <Row label="Taxa de entrega" value={formatMoney(draft.feesTotal)} />}
                <Divider sx={{ my: 1 }} />
                <Row label="Total" value={formatMoney(draft.total)} strong />
              </Stack>
            </CardContent>
          </Card>
        )}
        {error && <Alert severity="error">{error}</Alert>}
      </Stack>

      <StickyActionBar>
        <Typography variant="h6" sx={{ mr: 'auto' }}>{draft ? formatMoney(draft.total) : formatMoney(0)}</Typography>
        <Button variant="contained" onClick={finish} disabled={!draft || lines.length === 0 || saving || !!error}>Finalizar pedido</Button>
      </StickyActionBar>
    </PageContainer>
  );
}

function Row({ label, value, strong }: { label: string; value: string; strong?: boolean }) {
  return (
    <Box sx={{ display: 'flex', justifyContent: 'space-between' }}>
      <Typography variant={strong ? 'subtitle1' : 'body2'} sx={{ fontWeight: strong ? 700 : 400 }}>{label}</Typography>
      <Typography variant={strong ? 'subtitle1' : 'body2'} sx={{ fontWeight: strong ? 700 : 400 }}>{value}</Typography>
    </Box>
  );
}

/** Cliente cadastrado (busca por nome, telefone, documento) ou avulso (só nome e telefone). */
function CustomerSection(props: { customer: CustomerListItemDto | null; onCustomer: (c: CustomerListItemDto | null) => void; name: string; onName: (v: string) => void; phone: string; onPhone: (v: string) => void }) {
  const [input, setInput] = useState('');
  const [q, setQ] = useState('');
  useEffect(() => {
    const t = setTimeout(() => setQ(input), 300);
    return () => clearTimeout(t);
  }, [input]);
  const query = useSearchCustomers({ q: q || undefined, page: 1, pageSize: 10 }, { query: { enabled: q.length >= 2 } });
  const options = okData(query.data)?.items ?? [];

  return (
    <Stack spacing={1}>
      <Typography variant="subtitle2">Cliente</Typography>
      <Autocomplete
        value={props.customer}
        onChange={(_, v) => props.onCustomer(v)}
        inputValue={input}
        onInputChange={(_, v) => setInput(v)}
        options={props.customer && !options.some((o) => o.id === props.customer!.id) ? [props.customer, ...options] : options}
        getOptionLabel={(o) => (o.phone ? `${o.name} · ${formatPhone(o.phone)}` : o.name)}
        isOptionEqualToValue={(a, b) => a.id === b.id}
        filterOptions={(x) => x}
        loading={query.isFetching}
        noOptionsText={q.length < 2 ? 'Digite nome, telefone ou CPF/CNPJ' : 'Nenhum cliente — preencha abaixo como avulso'}
        renderInput={(params) => <TextField {...params} label="Buscar cliente cadastrado" />}
      />
      {!props.customer && (
        <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1}>
          <TextField label="Nome (cliente avulso)" value={props.name} onChange={(e) => props.onName(e.target.value)} />
          <TextField label="Telefone" value={props.phone} onChange={(e) => props.onPhone(e.target.value)} slotProps={{ htmlInput: { inputMode: 'tel' } }} />
        </Stack>
      )}
    </Stack>
  );
}
