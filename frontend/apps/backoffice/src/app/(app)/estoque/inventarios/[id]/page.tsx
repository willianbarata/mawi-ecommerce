'use client';

import Alert from '@mui/material/Alert';
import Button from '@mui/material/Button';
import Card from '@mui/material/Card';
import CardContent from '@mui/material/CardContent';
import FormControlLabel from '@mui/material/FormControlLabel';
import List from '@mui/material/List';
import ListItem from '@mui/material/ListItem';
import ListItemText from '@mui/material/ListItemText';
import Stack from '@mui/material/Stack';
import Switch from '@mui/material/Switch';
import Typography from '@mui/material/Typography';
import { ApiError, approveInventoryCount, cancelInventoryCount, okData, recordInventoryCount, useGetInventoryCount, useGetMeContext } from '@mawi/api-client';
import { LoadingSkeleton, PageContainer, PageHeader, QuantityField, StatusChip, StickyActionBar } from '@mawi/ui';
import { useParams, useRouter } from 'next/navigation';
import { useState } from 'react';
import { ItemPicker, type PickedItem } from '@/features/inventory/ItemPicker';
import { COUNT_STATUS } from '@/features/inventory/labels';
import { can } from '@/lib/permissions';

/**
 * Contagem no celular: escolha o item (digitando ou pelo leitor, que digita o código), informe a quantidade e "Registrar".
 * Com "Somar" ligado cada leitura soma à anterior.
 */
export default function InventarioPage() {
  const { id } = useParams<{ id: string }>();
  const router = useRouter();
  const query = useGetInventoryCount(id);
  const count = okData(query.data);
  const permissions = okData(useGetMeContext().data)?.permissions;
  const canApprove = can(permissions, 'inventory.counts.approve');
  const [item, setItem] = useState<PickedItem | null>(null);
  const [quantity, setQuantity] = useState<number | null>(1);
  const [add, setAdd] = useState(true);
  const [message, setMessage] = useState<{ ok: boolean; text: string } | null>(null);
  const [busy, setBusy] = useState(false);

  if (!count) return <PageContainer><LoadingSkeleton /></PageContainer>;
  const open = count.status === 'Open';

  const record = async () => {
    if (!item || quantity === null) return;
    setMessage(null);
    try {
      await recordInventoryCount(id, { itemId: item.id, variantId: null, quantity, add });
      setMessage({ ok: true, text: `${item.name}: ${add ? '+' : ''}${quantity} registrado.` });
      setItem(null);
      setQuantity(1);
      await query.refetch();
    } catch (e) {
      setMessage({ ok: false, text: e instanceof ApiError ? e.message : 'Não foi possível registrar.' });
    }
  };

  const finish = async (action: 'approve' | 'cancel') => {
    setBusy(true);
    try {
      if (action === 'approve') await approveInventoryCount(id);
      else await cancelInventoryCount(id);
      await query.refetch();
    } catch (e) {
      setMessage({ ok: false, text: e instanceof ApiError ? e.message : 'Não foi possível concluir.' });
    } finally {
      setBusy(false);
    }
  };

  return (
    <PageContainer maxWidth="sm">
      <PageHeader
        title={count.name}
        subtitle={`${count.countedLines} de ${count.lines} itens contados`}
        onBack={() => router.push('/estoque/inventarios')}
        actions={<StatusChip label={COUNT_STATUS[count.status]?.label ?? count.status} tone={COUNT_STATUS[count.status]?.tone ?? 'neutral'} />}
      />
      <Stack spacing={2} sx={{ pb: 10 }}>
        {open && (
          <Card>
            <CardContent>
              <Stack spacing={2}>
                <ItemPicker value={item} onChange={setItem} label="Item (nome ou código de barras)" autoFocus />
                <Stack direction="row" spacing={1} sx={{ alignItems: 'center' }}>
                  <QuantityField label="Quantidade" value={quantity} onChange={setQuantity} decimals={3} />
                  <FormControlLabel control={<Switch checked={add} onChange={(e) => setAdd(e.target.checked)} />} label="Somar" />
                </Stack>
                <Button variant="contained" size="large" onClick={record} disabled={!item || quantity === null}>Registrar</Button>
                {message && <Alert severity={message.ok ? 'success' : 'error'}>{message.text}</Alert>}
              </Stack>
            </CardContent>
          </Card>
        )}
        {open && count.blind && !canApprove && <Alert severity="info">Contagem cega: o saldo do sistema aparece só para quem aprova.</Alert>}
        {count.status === 'Approved' && <Alert severity="success">Inventário aprovado: {count.divergences} {count.divergences === 1 ? 'ajuste lançado' : 'ajustes lançados'} no estoque.</Alert>}
        {canApprove && open && count.divergences > 0 && <Alert severity="warning">{count.divergences} {count.divergences === 1 ? 'item com diferença' : 'itens com diferença'}. Ao aprovar, o estoque é ajustado.</Alert>}
        <List disablePadding>
          {count.items.map((l) => (
            <ListItem key={`${l.itemId}-${l.variantId ?? ''}`} divider secondaryAction={
              <Stack sx={{ alignItems: 'flex-end' }}>
                <Typography variant="subtitle2">{l.counted ?? '—'}</Typography>
                {l.difference !== null && l.difference !== 0 && <Typography variant="caption" color={l.difference < 0 ? 'error' : 'success.main'}>{l.difference > 0 ? '+' : ''}{l.difference}</Typography>}
              </Stack>
            }>
              <ListItemText primary={l.itemName} secondary={[l.sku, l.expected !== null && `sistema: ${l.expected}`].filter(Boolean).join(' · ')} />
            </ListItem>
          ))}
        </List>
        {count.items.length === 0 && <Typography color="text.secondary">Sem itens com saldo neste local. Registre o que encontrar na prateleira.</Typography>}
      </Stack>
      {open && (
        <StickyActionBar>
          <Button color="error" onClick={() => finish('cancel')} disabled={busy}>Cancelar</Button>
          {canApprove && <Button variant="contained" onClick={() => finish('approve')} disabled={busy || count.countedLines === 0}>Aprovar e ajustar</Button>}
        </StickyActionBar>
      )}
    </PageContainer>
  );
}
