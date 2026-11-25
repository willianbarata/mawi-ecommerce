'use client';

import Alert from '@mui/material/Alert';
import Button from '@mui/material/Button';
import Stack from '@mui/material/Stack';
import TextField from '@mui/material/TextField';
import ToggleButton from '@mui/material/ToggleButton';
import ToggleButtonGroup from '@mui/material/ToggleButtonGroup';
import { ApiError, createCustomer, okData } from '@orbe/api-client';
import { CpfCnpjField, PhoneField, ResponsiveDialog } from '@orbe/ui';
import { useState } from 'react';

/**
 * Cadastro rápido (RN-CUS-01): só o nome é obrigatório. Celular/e-mail repetido pede confirmação
 * (pode ser a mesma pessoa — sugira mesclar depois).
 */
export function CustomerQuickDialog({ open, onClose, onCreated }: { open: boolean; onClose: () => void; onCreated: (id: string) => void }) {
  const [type, setType] = useState<'Individual' | 'Company'>('Individual');
  const [name, setName] = useState('');
  const [phone, setPhone] = useState('');
  const [document, setDocument] = useState('');
  const [email, setEmail] = useState('');
  const [error, setError] = useState<string | null>(null);
  const [duplicate, setDuplicate] = useState(false);

  const save = async (allowDuplicate = false) => {
    setError(null);
    try {
      const id = okData(await createCustomer({ id: null, type, name, phone: phone || null, document: document || null, email: email || null, allowDuplicate }));
      setName('');
      setPhone('');
      setDocument('');
      setEmail('');
      setDuplicate(false);
      if (id) onCreated(id);
    } catch (e) {
      if (e instanceof ApiError && e.code === 'customers.possible_duplicate') {
        setDuplicate(true);
        setError(e.message);
      } else {
        setError(e instanceof ApiError ? Object.values(e.fieldErrors)[0] ?? e.message : 'Não foi possível salvar.');
      }
    }
  };

  return (
    <ResponsiveDialog
      open={open}
      title="Novo cliente"
      onClose={onClose}
      actions={
        <>
          <Button onClick={onClose}>Cancelar</Button>
          {duplicate ? (
            <Button variant="contained" color="warning" onClick={() => save(true)}>Cadastrar mesmo assim</Button>
          ) : (
            <Button variant="contained" onClick={() => save()} disabled={!name.trim()}>Salvar</Button>
          )}
        </>
      }
    >
      <Stack spacing={2} sx={{ pt: 1 }}>
        <ToggleButtonGroup exclusive value={type} onChange={(_, v) => v && setType(v)} size="small">
          <ToggleButton value="Individual">Pessoa física</ToggleButton>
          <ToggleButton value="Company">Empresa</ToggleButton>
        </ToggleButtonGroup>
        <TextField label={type === 'Company' ? 'Razão social / nome' : 'Nome'} value={name} onChange={(e) => setName(e.target.value)} required autoFocus />
        <PhoneField value={phone} onChange={setPhone} />
        <CpfCnpjField value={document} onChange={setDocument} label={type === 'Company' ? 'CNPJ' : 'CPF (opcional)'} />
        <TextField label="E-mail" type="email" value={email} onChange={(e) => setEmail(e.target.value)} />
        {error && <Alert severity={duplicate ? 'warning' : 'error'}>{error}</Alert>}
      </Stack>
    </ResponsiveDialog>
  );
}
