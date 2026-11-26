'use client';

import Alert from '@mui/material/Alert';
import Button from '@mui/material/Button';
import Card from '@mui/material/Card';
import Grid from '@mui/material/Grid';
import IconButton from '@mui/material/IconButton';
import List from '@mui/material/List';
import ListItem from '@mui/material/ListItem';
import ListItemText from '@mui/material/ListItemText';
import Stack from '@mui/material/Stack';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import DeleteOutlineIcon from '@mui/icons-material/DeleteOutline';
import { ApiError, createQuote, okData, type CustomerListItemDto } from '@orbe/api-client';
import { MoneyField, PageContainer, PageHeader, QuantityField, StickyActionBar } from '@orbe/ui';
import { formatMoney } from '@orbe/utils';
import { useRouter } from 'next/navigation';
import { useState } from 'react';
import { ItemPicker, type PickedItem } from '@/features/inventory/ItemPicker';
import { CustomerSection } from '@/features/sales/CustomerSection';

type Line = { itemId: string; name: string; price: number; quantity: number };

const inDays = (days: number) => {
  const d = new Date();
  d.setDate(d.getDate() + days);
  return d.toISOString().slice(0, 10);
};

/** Novo orçamento: os preços oficiais (tabela do cliente, promoções) são definidos pelo servidor ao salvar. */
export default function NovoOrcamentoPage() {
  const router = useRouter();
  const [customer, setCustomer] = useState<CustomerListItemDto | null>(null);
  const [name, setName] = useState('');
  const [phone, setPhone] = useState('');
  const [lines, setLines] = useState<Line[]>([]);
  const [picked, setPicked] = useState<PickedItem | null>(null);
  const [validUntil, setValidUntil] = useState(inDays(7));
  const [discount, setDiscount] = useState(0);
  const [deliveryFee, setDeliveryFee] = useState(0);
  const [conditions, setConditions] = useState('');
  const [notes, setNotes] = useState('');
  const [error, setError] = useState<string | null>(null);
  const [saving, setSaving] = useState(false);

  const add = (item: PickedItem | null) => {
    setPicked(null);
    if (!item) return;
    setLines((c) => (c.some((l) => l.itemId === item.id) ? c.map((l) => (l.itemId === item.id ? { ...l, quantity: l.quantity + 1 } : l)) : [...c, { itemId: item.id, name: item.name, price: item.price ?? 0, quantity: 1 }]));
  };

  const estimate = lines.reduce((s, l) => s + l.price * l.quantity, 0) - discount + deliveryFee;

  const save = async () => {
    setSaving(true);
    setError(null);
    try {
      const quote = okData(await createQuote({
        id: null,
        customerId: customer?.id ?? null,
        customerName: customer ? null : name || null,
        customerPhone: customer ? null : phone || null,
        lines: lines.map((l) => ({ itemId: l.itemId, variantId: null, quantity: l.quantity })),
        validUntil,
        discountAmount: discount || null,
        deliveryFee: deliveryFee || null,
        conditions: conditions || null,
        notes: notes || null,
      }));
      if (quote) router.replace(`/vendas/orcamentos/${quote.id}`);
    } catch (e) {
      setError(e instanceof ApiError ? e.message : 'Não foi possível salvar o orçamento.');
      setSaving(false);
    }
  };

  return (
    <PageContainer maxWidth="md">
      <PageHeader title="Novo orçamento" onBack={() => router.push('/vendas/orcamentos')} />
      <Stack spacing={3}>
        <CustomerSection customer={customer} onCustomer={setCustomer} name={name} onName={setName} phone={phone} onPhone={setPhone} />

        <Stack spacing={1}>
          <Typography variant="subtitle2">Itens</Typography>
          <ItemPicker value={picked} onChange={add} label="Buscar item ou ler o código" includeServices />
          {lines.length > 0 && (
            <Card variant="outlined">
              <List dense disablePadding>
                {lines.map((l) => (
                  <ListItem key={l.itemId} divider sx={{ gap: 1, flexWrap: 'wrap' }}>
                    <ListItemText primary={l.name} secondary={`${formatMoney(l.price)} cada (preço de tabela)`} sx={{ flex: '1 1 200px' }} />
                    <QuantityField size="small" label="Qtde" value={l.quantity} decimals={3} onChange={(v) => setLines((c) => c.map((x) => (x.itemId === l.itemId ? { ...x, quantity: v ?? 1 } : x)))} sx={{ width: 110 }} />
                    <Typography sx={{ minWidth: 100, textAlign: 'right' }}>{formatMoney(l.price * l.quantity)}</Typography>
                    <IconButton aria-label={`Remover ${l.name}`} onClick={() => setLines((c) => c.filter((x) => x.itemId !== l.itemId))}><DeleteOutlineIcon /></IconButton>
                  </ListItem>
                ))}
              </List>
            </Card>
          )}
        </Stack>

        <Grid container spacing={2}>
          <Grid size={{ xs: 12, sm: 4 }}>
            <TextField type="date" label="Válido até" value={validUntil} onChange={(e) => setValidUntil(e.target.value)} slotProps={{ inputLabel: { shrink: true } }} />
          </Grid>
          <Grid size={{ xs: 6, sm: 4 }}><MoneyField label="Desconto (R$)" value={discount} onChange={setDiscount} /></Grid>
          <Grid size={{ xs: 6, sm: 4 }}><MoneyField label="Frete / entrega" value={deliveryFee} onChange={setDeliveryFee} /></Grid>
        </Grid>
        <TextField label="Condições" value={conditions} onChange={(e) => setConditions(e.target.value)} multiline minRows={2} placeholder="Ex.: pagamento 50% na aprovação, entrega em 10 dias úteis, garantia de 90 dias" />
        <TextField label="Observações" value={notes} onChange={(e) => setNotes(e.target.value)} multiline minRows={2} />
        <Alert severity="info">Os preços ficam garantidos até a validade. Depois disso, ao converter em pedido, o sistema usa os preços do dia e avisa.</Alert>
        {error && <Alert severity="error">{error}</Alert>}
      </Stack>
      <StickyActionBar>
        <Typography sx={{ mr: 'auto' }}>Estimativa: <b>{formatMoney(Math.max(0, estimate))}</b></Typography>
        <Button variant="contained" onClick={save} disabled={lines.length === 0 || saving}>Salvar orçamento</Button>
      </StickyActionBar>
    </PageContainer>
  );
}
