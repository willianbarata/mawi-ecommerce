'use client';

import Alert from '@mui/material/Alert';
import Button from '@mui/material/Button';
import MenuItem from '@mui/material/MenuItem';
import Stack from '@mui/material/Stack';
import TextField from '@mui/material/TextField';
import ToggleButton from '@mui/material/ToggleButton';
import ToggleButtonGroup from '@mui/material/ToggleButtonGroup';
import { ApiError, postStockMovement, transferStock, type LocationDto } from '@orbe/api-client';
import { DateField, MoneyField, QuantityField, ResponsiveDialog } from '@orbe/ui';
import { useEffect, useState } from 'react';
import { ItemPicker, type PickedItem } from './ItemPicker';

export const MOVEMENT_LABELS: Record<string, string> = {
  PurchaseIn: 'Entrada',
  Sale: 'Venda',
  Return: 'Devolução',
  Adjustment: 'Ajuste',
  Loss: 'Perda/quebra',
  TransferOut: 'Transferência (saída)',
  TransferIn: 'Transferência (entrada)',
  ServiceOrderConsumption: 'Consumo em OS',
  RecipeConsumption: 'Ficha técnica',
  Count: 'Inventário',
  InitialBalance: 'Saldo inicial',
};

const errorMessage = (e: unknown) => (e instanceof ApiError ? Object.values(e.fieldErrors)[0] ?? e.message : 'Não foi possível salvar.');

const isFractional = (unit?: string) => !!unit && ['KG', 'G', 'L', 'ML', 'M', 'M2', 'M3'].includes(unit.toUpperCase());

/** Lançamento manual: entrada avulsa, saldo inicial, ajuste (+/-) ou perda. Saldo nunca é editado direto (RN-INV-01). */
export function MovementDialog({ open, onClose, onDone, locations, initialItem }: { open: boolean; onClose: () => void; onDone: () => void; locations: LocationDto[]; initialItem?: PickedItem | null }) {
  const [item, setItem] = useState<PickedItem | null>(initialItem ?? null);
  const [kind, setKind] = useState('PurchaseIn');
  const [direction, setDirection] = useState<'in' | 'out'>('in');
  const [quantity, setQuantity] = useState<number | null>(null);
  const [cost, setCost] = useState<number | null>(null);
  const [reason, setReason] = useState('');
  const [lot, setLot] = useState('');
  const [expires, setExpires] = useState('');
  const [serials, setSerials] = useState('');
  const [locationId, setLocationId] = useState('');
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  useEffect(() => {
    if (open) {
      setItem(initialItem ?? null);
      setQuantity(null);
      setReason('');
      setLot('');
      setExpires('');
      setSerials('');
      setError(null);
      setLocationId(locations.find((l) => l.isDefault)?.id ?? locations[0]?.id ?? '');
    }
  }, [open, initialItem, locations]);

  const needsCost = kind === 'PurchaseIn' || kind === 'InitialBalance';
  const needsReason = kind === 'Adjustment' || kind === 'Loss';

  const save = async () => {
    if (!item || !quantity) return;
    setBusy(true);
    setError(null);
    try {
      await postStockMovement({
        itemId: item.id,
        variantId: null,
        locationId: locationId || null,
        kind,
        quantity: kind === 'Adjustment' && direction === 'out' ? -quantity : quantity,
        unitCost: needsCost ? cost : null,
        reason: reason || null,
        lotNumber: lot || null,
        lotExpiresOn: expires || null,
        serials: serials.trim() ? serials.split(/[\s,;]+/).filter(Boolean) : null,
      });
      onDone();
    } catch (e) {
      setError(errorMessage(e));
    } finally {
      setBusy(false);
    }
  };

  return (
    <ResponsiveDialog
      open={open}
      title="Lançar movimento"
      onClose={onClose}
      actions={
        <>
          <Button onClick={onClose}>Cancelar</Button>
          <Button variant="contained" onClick={save} disabled={busy || !item || !quantity || (needsReason && !reason.trim())}>Lançar</Button>
        </>
      }
    >
      <Stack spacing={2} sx={{ pt: 1 }}>
        <ItemPicker value={item} onChange={setItem} autoFocus={!initialItem} />
        <TextField select label="Tipo" value={kind} onChange={(e) => setKind(e.target.value)}>
          {['PurchaseIn', 'InitialBalance', 'Adjustment', 'Loss'].map((k) => <MenuItem key={k} value={k}>{MOVEMENT_LABELS[k]}</MenuItem>)}
        </TextField>
        {kind === 'Adjustment' && (
          <ToggleButtonGroup exclusive size="small" value={direction} onChange={(_, v) => v && setDirection(v)}>
            <ToggleButton value="in">Somar ao estoque</ToggleButton>
            <ToggleButton value="out">Tirar do estoque</ToggleButton>
          </ToggleButtonGroup>
        )}
        {locations.length > 1 && (
          <TextField select label="Local" value={locationId} onChange={(e) => setLocationId(e.target.value)}>
            {locations.map((l) => <MenuItem key={l.id} value={l.id}>{l.name}</MenuItem>)}
          </TextField>
        )}
        <QuantityField label="Quantidade" value={quantity} onChange={setQuantity} unit={item?.unit} decimals={isFractional(item?.unit) ? 3 : 0} />
        {needsCost && <MoneyField label="Custo unitário" value={cost} onChange={setCost} />}
        {needsReason && <TextField label="Motivo" value={reason} onChange={(e) => setReason(e.target.value)} required placeholder="Ex.: embalagem danificada" />}
        {(kind === 'PurchaseIn' || kind === 'InitialBalance') && (
          <Stack direction={{ xs: 'column', sm: 'row' }} spacing={2}>
            <TextField label="Lote (opcional)" value={lot} onChange={(e) => setLot(e.target.value)} />
            <DateField label="Validade" value={expires} onChange={setExpires} />
          </Stack>
        )}
        <TextField label="Números de série/IMEI (opcional)" value={serials} onChange={(e) => setSerials(e.target.value)} multiline minRows={1} helperText="Um por unidade, separados por espaço ou vírgula." />
        {error && <Alert severity="error">{error}</Alert>}
      </Stack>
    </ResponsiveDialog>
  );
}

export function TransferDialog({ open, onClose, onDone, locations, initialItem }: { open: boolean; onClose: () => void; onDone: () => void; locations: LocationDto[]; initialItem?: PickedItem | null }) {
  const [item, setItem] = useState<PickedItem | null>(initialItem ?? null);
  const [from, setFrom] = useState('');
  const [to, setTo] = useState('');
  const [quantity, setQuantity] = useState<number | null>(null);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    if (open) {
      setItem(initialItem ?? null);
      setQuantity(null);
      setError(null);
      setFrom(locations.find((l) => l.isDefault)?.id ?? locations[0]?.id ?? '');
      setTo(locations.find((l) => !l.isDefault)?.id ?? '');
    }
  }, [open, initialItem, locations]);

  const save = async () => {
    if (!item || !quantity) return;
    setError(null);
    try {
      await transferStock({ itemId: item.id, variantId: null, fromLocationId: from, toLocationId: to, quantity });
      onDone();
    } catch (e) {
      setError(errorMessage(e));
    }
  };

  return (
    <ResponsiveDialog
      open={open}
      title="Transferir entre locais"
      onClose={onClose}
      actions={
        <>
          <Button onClick={onClose}>Cancelar</Button>
          <Button variant="contained" onClick={save} disabled={!item || !quantity || !from || !to || from === to}>Transferir</Button>
        </>
      }
    >
      <Stack spacing={2} sx={{ pt: 1 }}>
        {locations.length < 2 && <Alert severity="info">Cadastre outro local (depósito, carro do técnico) para transferir.</Alert>}
        <ItemPicker value={item} onChange={setItem} />
        <TextField select label="De" value={from} onChange={(e) => setFrom(e.target.value)}>
          {locations.map((l) => <MenuItem key={l.id} value={l.id}>{l.name}</MenuItem>)}
        </TextField>
        <TextField select label="Para" value={to} onChange={(e) => setTo(e.target.value)}>
          {locations.filter((l) => l.id !== from).map((l) => <MenuItem key={l.id} value={l.id}>{l.name}</MenuItem>)}
        </TextField>
        <QuantityField label="Quantidade" value={quantity} onChange={setQuantity} unit={item?.unit} decimals={isFractional(item?.unit) ? 3 : 0} />
        {error && <Alert severity="error">{error}</Alert>}
      </Stack>
    </ResponsiveDialog>
  );
}
