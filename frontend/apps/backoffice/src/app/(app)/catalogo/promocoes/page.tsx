'use client';

import Alert from '@mui/material/Alert';
import Button from '@mui/material/Button';
import Card from '@mui/material/Card';
import CardContent from '@mui/material/CardContent';
import IconButton from '@mui/material/IconButton';
import MenuItem from '@mui/material/MenuItem';
import Stack from '@mui/material/Stack';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import AddIcon from '@mui/icons-material/Add';
import DeleteOutlineIcon from '@mui/icons-material/DeleteOutline';
import { ApiError, okData, quotePrices, useListPromotions, type PriceQuote } from '@mawi/api-client';
import { EmptyState, PageContainer, PageHeader, QuantityField, ResponsiveList, StatusChip } from '@mawi/ui';
import { formatMoney } from '@mawi/utils';
import { useRouter } from 'next/navigation';
import { useState } from 'react';
import { CHANNELS } from '@/features/catalog/labels';
import { describePromotion } from '@/features/catalog/pricing';
import { ItemPicker, type PickedItem } from '@/features/inventory/ItemPicker';

/** Promoções (CA-CAT-02) e simulador do preço efetivo (RN-CAT-02). */
export default function PromocoesPage() {
  const router = useRouter();
  const query = useListPromotions();
  const promotions = okData(query.data) ?? [];

  return (
    <PageContainer>
      <PageHeader
        title="Promoções"
        subtitle="Não acumulam no mesmo item: vale a que der mais desconto."
        onBack={() => router.push('/catalogo')}
        actions={<Button variant="contained" startIcon={<AddIcon />} onClick={() => router.push('/catalogo/promocoes/novo')}>Nova promoção</Button>}
      />
      <Stack spacing={3}>
        <ResponsiveList
          rows={promotions}
          getRowId={(r) => r.id}
          loading={query.isLoading}
          error={query.isError}
          onRetry={() => query.refetch()}
          onRowClick={(r) => router.push(`/catalogo/promocoes/${r.id}`)}
          empty={<EmptyState title="Nenhuma promoção" description="Crie leve 3 pague 2, happy hour, desconto na loja online ou frete grátis." action={<Button variant="contained" onClick={() => router.push('/catalogo/promocoes/novo')}>Nova promoção</Button>} />}
          columns={[
            { field: 'name', headerName: 'Promoção', flex: 2, mobile: 'title' },
            { field: 'kind', headerName: 'Regra', flex: 2, mobile: 'subtitle', render: (r) => describePromotion(r) },
            { field: 'channels', headerName: 'Canais', flex: 1, mobile: 'hidden', render: (r) => (r.channels.length ? r.channels.map((c) => CHANNELS[c] ?? c).join(', ') : 'Todos') },
            { field: 'isActive', headerName: 'Situação', flex: 1, mobile: 'meta', render: (r) => <StatusChip label={r.isActive ? 'Ativa' : 'Pausada'} tone={r.isActive ? 'success' : 'neutral'} /> },
          ]}
        />
        <Simulator />
      </Stack>
    </PageContainer>
  );
}

/** Monte um carrinho e veja o preço que o cliente pagaria agora (mesmo motor do PDV e da loja). */
function Simulator() {
  const [lines, setLines] = useState<{ item: PickedItem; quantity: number }[]>([]);
  const [picked, setPicked] = useState<PickedItem | null>(null);
  const [channel, setChannel] = useState('pos');
  const [tags, setTags] = useState('');
  const [quote, setQuote] = useState<PriceQuote | null>(null);
  const [error, setError] = useState<string | null>(null);

  const run = async () => {
    setError(null);
    try {
      const result = okData(await quotePrices({ channel, customerTags: tags.split(',').map((t) => t.trim()).filter(Boolean), lines: lines.map((l) => ({ itemId: l.item.id, variantId: null, quantity: l.quantity })) }));
      setQuote(result ?? null);
    } catch (e) {
      setError(e instanceof ApiError ? e.message : 'Não foi possível simular.');
    }
  };

  return (
    <Card>
      <CardContent>
        <Typography variant="subtitle1" gutterBottom>Simular preço</Typography>
        <Stack spacing={2}>
          <Stack direction={{ xs: 'column', sm: 'row' }} spacing={2}>
            <TextField select label="Canal" value={channel} onChange={(e) => setChannel(e.target.value)} sx={{ minWidth: 180 }}>
              {Object.entries(CHANNELS).map(([k, v]) => <MenuItem key={k} value={k}>{v}</MenuItem>)}
            </TextField>
            <TextField label="Etiquetas do cliente" value={tags} onChange={(e) => setTags(e.target.value)} placeholder="Ex.: revenda" />
          </Stack>
          <ItemPicker value={picked} onChange={(item) => { setPicked(null); if (item) setLines((l) => [...l, { item, quantity: 1 }]); }} label="Adicionar item ao carrinho" />
          {lines.map((l, i) => (
            <Stack key={`${l.item.id}-${i}`} direction="row" spacing={1} sx={{ alignItems: 'center' }}>
              <Typography sx={{ flex: 1 }}>{l.item.name}</Typography>
              <QuantityField label="Qtd." value={l.quantity} onChange={(v) => setLines((all) => all.map((x, j) => (j === i ? { ...x, quantity: v ?? 1 } : x)))} sx={{ width: 110 }} />
              <IconButton aria-label="Remover do carrinho" onClick={() => setLines((all) => all.filter((_, j) => j !== i))}><DeleteOutlineIcon /></IconButton>
            </Stack>
          ))}
          <Button variant="outlined" onClick={run} disabled={lines.length === 0} sx={{ alignSelf: 'flex-start' }}>Calcular</Button>
          {error && <Alert severity="error">{error}</Alert>}
          {quote && (
            <Stack spacing={0.5} data-testid="quote">
              {quote.lines.map((l) => (
                <Stack key={`${l.itemId}-${l.quantity}`} direction="row" spacing={1}>
                  <Typography sx={{ flex: 1 }}>{l.quantity} × {l.name}{l.promotionName ? ` — ${l.promotionName}` : ''}</Typography>
                  <Typography>{formatMoney(l.total)}</Typography>
                </Stack>
              ))}
              <Typography variant="body2" color="text.secondary">Subtotal {formatMoney(quote.subtotal)} · desconto {formatMoney(quote.discount)}{quote.freeShipping ? ' · frete grátis' : ''}</Typography>
              <Typography variant="h6">Total {formatMoney(quote.total)}</Typography>
            </Stack>
          )}
        </Stack>
      </CardContent>
    </Card>
  );
}
