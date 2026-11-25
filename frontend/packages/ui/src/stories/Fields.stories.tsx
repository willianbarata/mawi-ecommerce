import type { Meta, StoryObj } from '@storybook/react-vite';
import Stack from '@mui/material/Stack';
import { useState } from 'react';
import { AddressForm, CepField, CpfCnpjField, emptyAddress, MoneyField, PhoneField, QuantityField } from '../components/form/Fields';

function FieldsDemo() {
  const [money, setMoney] = useState<number | null>(49.9);
  const [qty, setQty] = useState<number | null>(0.3);
  const [doc, setDoc] = useState('');
  const [phone, setPhone] = useState('');
  const [cep, setCep] = useState('');
  return (
    <Stack spacing={2} sx={{ maxWidth: 420 }}>
      <MoneyField label="Preço" value={money} onChange={setMoney} />
      <QuantityField label="Peso" value={qty} onChange={setQty} unit="kg" decimals={3} />
      <CpfCnpjField value={doc} onChange={setDoc} />
      <PhoneField value={phone} onChange={setPhone} />
      <CepField value={cep} onChange={setCep} />
    </Stack>
  );
}

function AddressDemo() {
  const [value, setValue] = useState(emptyAddress);
  return (
    <AddressForm
      value={value}
      onChange={setValue}
      lookup={async () => ({ street: 'Praça da Sé', district: 'Sé', city: 'São Paulo', state: 'SP' })}
    />
  );
}

const meta: Meta = { title: 'Formulário/Campos brasileiros' };
export default meta;

export const Campos: StoryObj = { render: () => <FieldsDemo /> };
export const Endereco: StoryObj = { name: 'Endereço com busca de CEP', render: () => <AddressDemo /> };
