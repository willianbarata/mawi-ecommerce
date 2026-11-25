import type { Meta, StoryObj } from '@storybook/react-vite';
import Grid from '@mui/material/Grid';
import Stack from '@mui/material/Stack';
import { formatMoney } from '@orbe/utils';
import { ResponsiveList, StatCard, StatusChip } from '../components/data/DataDisplay';

const rows = [
  { id: '1', name: 'Pizza Calabresa', category: 'Pizzas', price: 49.9, status: 'Ativo' },
  { id: '2', name: 'Refrigerante 2L', category: 'Bebidas', price: 14, status: 'Ativo' },
  { id: '3', name: 'Pudim', category: 'Sobremesas', price: 12, status: 'Inativo' },
];

const meta: Meta = { title: 'Dados/Listas e indicadores' };
export default meta;

export const Lista: StoryObj = {
  name: 'Lista responsiva (troque o viewport para celular)',
  render: () => (
    <ResponsiveList
      rows={rows}
      getRowId={(r) => r.id}
      onRowClick={() => undefined}
      columns={[
        { field: 'name', headerName: 'Nome', mobile: 'title' },
        { field: 'category', headerName: 'Categoria', mobile: 'subtitle' },
        { field: 'price', headerName: 'Preço', mobile: 'trailing', render: (r) => formatMoney(r.price) },
        { field: 'status', headerName: 'Situação', mobile: 'meta', render: (r) => <StatusChip label={r.status} tone={r.status === 'Ativo' ? 'success' : 'neutral'} /> },
      ]}
    />
  ),
};

export const Indicadores: StoryObj = {
  render: () => (
    <Grid container spacing={2}>
      <Grid size={{ xs: 12, md: 4 }}><StatCard label="Vendas hoje" value={formatMoney(3250.4)} delta={12.5} hint="vs. ontem" /></Grid>
      <Grid size={{ xs: 12, md: 4 }}><StatCard label="Ticket médio" value={formatMoney(48.9)} delta={-3.2} /></Grid>
      <Grid size={{ xs: 12, md: 4 }}><StatCard label="Pedidos em aberto" value="7" /></Grid>
    </Grid>
  ),
};

export const Status: StoryObj = {
  render: () => (
    <Stack direction="row" spacing={1}>
      <StatusChip label="Novo" tone="info" />
      <StatusChip label="Em preparo" tone="progress" />
      <StatusChip label="Atrasado" tone="warning" />
      <StatusChip label="Pago" tone="success" />
      <StatusChip label="Cancelado" tone="danger" />
      <StatusChip label="Rascunho" tone="neutral" />
    </Stack>
  ),
};
