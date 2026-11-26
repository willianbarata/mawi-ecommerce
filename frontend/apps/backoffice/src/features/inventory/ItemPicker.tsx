'use client';

import Autocomplete from '@mui/material/Autocomplete';
import Stack from '@mui/material/Stack';
import TextField from '@mui/material/TextField';
import { okData, useSearchCatalogItems, type ItemSummaryDto } from '@orbe/api-client';
import { BarcodeScanButton } from '@orbe/ui';
import { useEffect, useMemo, useState } from 'react';

export interface PickedItem {
  id: string;
  name: string;
  sku: string | null;
  unit: string;
  price?: number;
}

/**
 * Busca de item do catálogo por nome, SKU ou código de barras. Estoque: só produtos/insumos;
 * venda (includeServices): produtos, kits e serviços — insumo não se vende.
 * O botão de câmera lê o código e, havendo um único resultado, já seleciona o item.
 */
export function ItemPicker({ value, onChange, label = 'Item', autoFocus, includeServices = false }: { value: PickedItem | null; onChange: (item: PickedItem | null) => void; label?: string; autoFocus?: boolean; includeServices?: boolean }) {
  const [input, setInput] = useState('');
  const [q, setQ] = useState('');
  const [scanned, setScanned] = useState<string | null>(null);
  useEffect(() => {
    const t = setTimeout(() => setQ(input), 300);
    return () => clearTimeout(t);
  }, [input]);
  const query = useSearchCatalogItems({ q: q || undefined, page: 1, pageSize: 20 }, { query: { enabled: q.length >= 2 } });
  const options: PickedItem[] = useMemo(
    () => (okData(query.data)?.items ?? []).filter((i: ItemSummaryDto) => (includeServices ? i.type !== 'Ingredient' : i.type !== 'Service')).map((i) => ({ id: i.id, name: i.name, sku: i.sku, unit: i.unit, price: i.price })),
    [query.data, includeServices],
  );

  useEffect(() => {
    if (scanned && q === scanned && !query.isFetching && query.isSuccess) {
      if (options.length === 1) onChange(options[0] ?? null);
      setScanned(null);
    }
  }, [scanned, q, query.isFetching, query.isSuccess, options, onChange]);

  // Item escolhido e limpo pelo pai (ex.: adicionado ao pedido): a busca volta vazia.
  useEffect(() => {
    if (!value) setInput('');
  }, [value]);

  const onScan = (code: string) => {
    setScanned(code);
    setInput(code);
    setQ(code);
  };

  return (
    <Stack direction="row" spacing={0.5} sx={{ alignItems: 'center' }}>
      <Autocomplete
        sx={{ flex: 1 }}
        value={value}
        onChange={(_, v) => onChange(v)}
        inputValue={input}
        onInputChange={(_, v) => setInput(v)}
        options={value && !options.some((o) => o.id === value.id) ? [value, ...options] : options}
        getOptionLabel={(o) => (o.sku ? `${o.name} · ${o.sku}` : o.name)}
        isOptionEqualToValue={(a, b) => a.id === b.id}
        filterOptions={(x) => x}
        loading={query.isFetching}
        noOptionsText={q.length < 2 ? 'Digite nome, SKU ou código de barras' : 'Nenhum item encontrado'}
        renderInput={(params) => <TextField {...params} label={label} autoFocus={autoFocus} />}
      />
      <BarcodeScanButton onDetected={onScan} />
    </Stack>
  );
}
