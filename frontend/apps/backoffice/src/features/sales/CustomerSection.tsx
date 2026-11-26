'use client';

import Autocomplete from '@mui/material/Autocomplete';
import Stack from '@mui/material/Stack';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import { okData, useSearchCustomers, type CustomerListItemDto } from '@orbe/api-client';
import { formatPhone } from '@orbe/utils';
import { useEffect, useState } from 'react';

/** Cliente cadastrado (busca por nome, telefone, documento) ou avulso (só nome e telefone). */
export function CustomerSection(props: { customer: CustomerListItemDto | null; onCustomer: (c: CustomerListItemDto | null) => void; name: string; onName: (v: string) => void; phone: string; onPhone: (v: string) => void }) {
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
