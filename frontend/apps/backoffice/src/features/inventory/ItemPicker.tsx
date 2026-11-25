'use client';

import Autocomplete from '@mui/material/Autocomplete';
import TextField from '@mui/material/TextField';
import { okData, useSearchCatalogItems, type ItemSummaryDto } from '@orbe/api-client';
import { useEffect, useState } from 'react';

export interface PickedItem {
  id: string;
  name: string;
  sku: string | null;
  unit: string;
}

/** Busca de item do catálogo por nome, SKU ou código de barras (só produtos controlam estoque). */
export function ItemPicker({ value, onChange, label = 'Item', autoFocus }: { value: PickedItem | null; onChange: (item: PickedItem | null) => void; label?: string; autoFocus?: boolean }) {
  const [input, setInput] = useState('');
  const [q, setQ] = useState('');
  useEffect(() => {
    const t = setTimeout(() => setQ(input), 300);
    return () => clearTimeout(t);
  }, [input]);
  const query = useSearchCatalogItems({ q: q || undefined, page: 1, pageSize: 20 }, { query: { enabled: q.length >= 2 } });
  const options: PickedItem[] = (okData(query.data)?.items ?? [])
    .filter((i: ItemSummaryDto) => i.type !== 'Service')
    .map((i) => ({ id: i.id, name: i.name, sku: i.sku, unit: i.unit }));

  return (
    <Autocomplete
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
  );
}
