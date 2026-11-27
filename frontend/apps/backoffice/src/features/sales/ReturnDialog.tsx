'use client';

import Alert from '@mui/material/Alert';
import Autocomplete from '@mui/material/Autocomplete';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Checkbox from '@mui/material/Checkbox';
import CircularProgress from '@mui/material/CircularProgress';
import Dialog from '@mui/material/Dialog';
import DialogActions from '@mui/material/DialogActions';
import DialogContent from '@mui/material/DialogContent';
import DialogTitle from '@mui/material/DialogTitle';
import FormControlLabel from '@mui/material/FormControlLabel';
import MenuItem from '@mui/material/MenuItem';
import Stack from '@mui/material/Stack';
import Tab from '@mui/material/Tab';
import Tabs from '@mui/material/Tabs';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import {
  type ItemSummaryDto,
  type OrderDto,
  createOrderExchange,
  createOrderReturn,
  okData,
  useSearchCatalogItems,
} from '@orbe/api-client';
import { formatMoney } from '@orbe/utils';
import { useRouter } from 'next/navigation';
import { useState } from 'react';

interface ReturnLineState {
  orderLineId: string;
  itemId: string;
  variantId?: string | null;
  name: string;
  maxQuantity: number;
  quantity: number;
  selected: boolean;
  destination: 'Restock' | 'Loss';
  unitPrice: number;
}

export function ReturnDialog({
  order,
  onClose,
  onDone,
}: {
  order: OrderDto;
  onClose: () => void;
  onDone: () => void;
}) {
  const router = useRouter();
  const [mode, setMode] = useState<'return' | 'exchange'>('return');
  const [reason, setReason] = useState('');
  const [refundMethod, setRefundMethod] = useState<'StoreCredit' | 'Cash' | 'Reversal'>('StoreCredit');
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState<string | null>(null);

  // Linhas do pedido para devolução
  const [lines, setLines] = useState<ReturnLineState[]>(() =>
    order.lines.map((l) => ({
      orderLineId: l.id,
      itemId: l.itemId,
      variantId: l.variantId,
      name: l.name,
      maxQuantity: l.quantity,
      quantity: 1,
      selected: false,
      destination: 'Restock',
      unitPrice: l.quantity > 0 ? l.total / l.quantity : l.unitPrice,
    }))
  );

  // Busca de novo item para troca
  const [searchItem, setSearchItem] = useState('');
  const [selectedItem, setSelectedItem] = useState<ItemSummaryDto | null>(null);
  const [newItemQty, setNewItemQty] = useState(1);
  const itemsQuery = useSearchCatalogItems({ q: searchItem || undefined, pageSize: 10 });
  const searchResults = okData(itemsQuery.data)?.items ?? [];

  const updateLine = (index: number, patch: Partial<ReturnLineState>) => {
    setLines((prev) => prev.map((l, i) => (i === index ? { ...l, ...patch } : l)));
  };

  const selectedLines = lines.filter((l) => l.selected);
  const totalReturn = selectedLines.reduce((acc, l) => acc + l.quantity * l.unitPrice, 0);

  const handleSubmit = async () => {
    if (selectedLines.length === 0) {
      setError('Selecione pelo menos um item para devolver.');
      return;
    }
    if (!reason.trim()) {
      setError('Informe o motivo da devolução/troca.');
      return;
    }

    if (mode === 'exchange' && !selectedItem) {
      setError('Selecione o novo item desejado para a troca.');
      return;
    }

    setSaving(true);
    setError(null);

    try {
      if (mode === 'return') {
        const payload = {
          reason: reason.trim(),
          refundMethod,
          lines: selectedLines.map((l) => ({
            orderLineId: l.orderLineId,
            itemId: l.itemId,
            variantId: l.variantId ?? null,
            quantity: l.quantity,
            destination: l.destination,
          })),
        };
        const res = await createOrderReturn(order.id, payload);
        okData(res);
        onDone();
      } else {
        const payload = {
          reason: reason.trim(),
          returnedLines: selectedLines.map((l) => ({
            orderLineId: l.orderLineId,
            itemId: l.itemId,
            variantId: l.variantId ?? null,
            quantity: l.quantity,
            destination: l.destination,
          })),
          newLines: [
            {
              itemId: selectedItem!.id,
              variantId: null,
              quantity: newItemQty,
              notes: null,
            },
          ],
        };
        const res = await createOrderExchange(order.id, payload);
        const data = okData(res);
        onClose();
        if (data?.newOrder?.id) {
          router.push(`/vendas/${data.newOrder.id}`);
        } else {
          onDone();
        }
      }
    } catch (e: unknown) {
      setError(e instanceof Error ? e.message : 'Falha ao processar solicitação.');
    } finally {
      setSaving(false);
    }
  };

  return (
    <Dialog open onClose={onClose} maxWidth="sm" fullWidth>
      <DialogTitle>Trocas e Devoluções — Pedido #{order.number ?? ''}</DialogTitle>
      <DialogContent>
        <Stack spacing={2} sx={{ mt: 1 }}>
          <Tabs
            value={mode}
            onChange={(_, val) => setMode(val)}
            variant="fullWidth"
            sx={{ borderBottom: 1, borderColor: 'divider' }}
          >
            <Tab label="Devolução" value="return" />
            <Tab label="Troca (CA-SAL-03)" value="exchange" />
          </Tabs>

          {error && <Alert severity="error">{error}</Alert>}

          <Typography variant="subtitle2">Itens do pedido a devolver</Typography>
          <Stack spacing={1}>
            {lines.map((line, idx) => (
              <Box
                key={line.orderLineId}
                sx={{
                  p: 1.5,
                  border: 1,
                  borderColor: line.selected ? 'primary.main' : 'divider',
                  borderRadius: 1,
                  bgcolor: line.selected ? 'action.hover' : 'background.paper',
                }}
              >
                <Stack direction="row" alignItems="center" justifyContent="space-between">
                  <FormControlLabel
                    control={
                      <Checkbox
                        checked={line.selected}
                        onChange={(e) => updateLine(idx, { selected: e.target.checked })}
                      />
                    }
                    label={
                      <Box>
                        <Typography variant="body2" sx={{ fontWeight: 600 }}>
                          {line.name}
                        </Typography>
                        <Typography variant="caption" color="text.secondary">
                          {formatMoney(line.unitPrice)} un · Máx: {line.maxQuantity}
                        </Typography>
                      </Box>
                    }
                  />
                  {line.selected && (
                    <Typography variant="body2" sx={{ fontWeight: 600 }}>
                      {formatMoney(line.quantity * line.unitPrice)}
                    </Typography>
                  )}
                </Stack>

                {line.selected && (
                  <Stack direction="row" spacing={2} sx={{ mt: 1, pl: 4 }}>
                    <TextField
                      size="small"
                      type="number"
                      label="Quantidade"
                      value={line.quantity}
                      onChange={(e) => {
                        const val = Math.max(1, Math.min(line.maxQuantity, Number(e.target.value) || 1));
                        updateLine(idx, { quantity: val });
                      }}
                      inputProps={{ min: 1, max: line.maxQuantity }}
                      sx={{ width: 120 }}
                    />
                    <TextField
                      select
                      size="small"
                      label="Destino do item"
                      value={line.destination}
                      onChange={(e) =>
                        updateLine(idx, { destination: e.target.value as 'Restock' | 'Loss' })
                      }
                      sx={{ width: 180 }}
                    >
                      <MenuItem value="Restock">Voltar ao estoque</MenuItem>
                      <MenuItem value="Loss">Descarte / perda</MenuItem>
                    </TextField>
                  </Stack>
                )}
              </Box>
            ))}
          </Stack>

          {selectedLines.length > 0 && (
            <Box sx={{ display: 'flex', justifyContent: 'space-between', px: 1, py: 0.5 }}>
              <Typography variant="subtitle2">Total a devolver:</Typography>
              <Typography variant="subtitle2" color="primary">
                {formatMoney(totalReturn)}
              </Typography>
            </Box>
          )}

          <TextField
            required
            label="Motivo da devolução/troca"
            value={reason}
            onChange={(e) => setReason(e.target.value)}
            placeholder="Ex.: Tamanho incorreto, defeito no zíper, etc."
          />

          {mode === 'return' ? (
            <TextField
              select
              label="Forma de reembolso"
              value={refundMethod}
              onChange={(e) =>
                setRefundMethod(e.target.value as 'StoreCredit' | 'Cash' | 'Reversal')
              }
              helperText={
                refundMethod === 'StoreCredit'
                  ? 'Gera crédito de vale-troca para o cliente usar em compras futuras.'
                  : refundMethod === 'Cash'
                    ? 'Devolução imediata em dinheiro pelo caixa.'
                    : 'Estorno do pagamento original.'
              }
            >
              <MenuItem value="StoreCredit">Vale-troca (crédito da loja)</MenuItem>
              <MenuItem value="Cash">Dinheiro</MenuItem>
              <MenuItem value="Reversal">Estorno</MenuItem>
            </TextField>
          ) : (
            <Stack spacing={1.5} sx={{ p: 1.5, border: 1, borderColor: 'primary.light', borderRadius: 1 }}>
              <Typography variant="subtitle2" color="primary">
                Novo item para a troca (CA-SAL-03)
              </Typography>
              <Typography variant="caption" color="text.secondary">
                Gera nova venda vinculada. Se o valor for igual ao total devolvido, a venda fica 100% paga sem nova cobrança.
              </Typography>
              <Autocomplete
                options={searchResults}
                getOptionLabel={(option) => `${option.name} — ${formatMoney(option.price)}`}
                value={selectedItem}
                onChange={(_, val) => setSelectedItem(val)}
                onInputChange={(_, val) => setSearchItem(val)}
                loading={itemsQuery.isLoading}
                renderInput={(params) => (
                  <TextField
                    {...params}
                    label="Buscar produto do catálogo"
                    placeholder="Digite o nome do produto..."
                    InputProps={{
                      ...params.InputProps,
                      endAdornment: (
                        <>
                          {itemsQuery.isLoading ? <CircularProgress color="inherit" size={20} /> : null}
                          {params.InputProps.endAdornment}
                        </>
                      ),
                    }}
                  />
                )}
              />
              {selectedItem && (
                <Stack direction="row" spacing={2} alignItems="center">
                  <TextField
                    size="small"
                    type="number"
                    label="Quantidade"
                    value={newItemQty}
                    onChange={(e) => setNewItemQty(Math.max(1, Number(e.target.value) || 1))}
                    inputProps={{ min: 1 }}
                    sx={{ width: 120 }}
                  />
                  <Typography variant="body2">
                    Novo valor: {formatMoney(selectedItem.price * newItemQty)}
                  </Typography>
                </Stack>
              )}
            </Stack>
          )}
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose} disabled={saving}>
          Cancelar
        </Button>
        <Button
          variant="contained"
          onClick={handleSubmit}
          disabled={saving || selectedLines.length === 0}
        >
          {saving ? 'Processando...' : mode === 'return' ? 'Confirmar devolução' : 'Confirmar troca'}
        </Button>
      </DialogActions>
    </Dialog>
  );
}
