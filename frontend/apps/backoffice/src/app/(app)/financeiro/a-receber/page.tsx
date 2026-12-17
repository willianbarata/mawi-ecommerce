'use client';

import Alert from '@mui/material/Alert';
import Button from '@mui/material/Button';
import MenuItem from '@mui/material/MenuItem';
import Stack from '@mui/material/Stack';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import AddIcon from '@mui/icons-material/Add';
import {
  cancelReceivable,
  createReceivable,
  okData,
  receiveReceivable,
  useListFinancialAccounts,
  useSearchReceivables,
  type ReceivableSummaryDto
} from '@mawi/api-client';
import { EmptyState, PageContainer, PageHeader, ResponsiveDialog, ResponsiveList, StatusChip } from '@mawi/ui';
import { formatDate, formatMoney } from '@mawi/utils';
import { useState } from 'react';
import { FinanceNav } from '@/features/finance/FinanceNav';

export default function ContasAReceberPage() {
  const [statusFilter, setStatusFilter] = useState('');
  const [page, setPage] = useState(1);
  const [openNew, setOpenNew] = useState(false);
  const [openReceive, setOpenReceive] = useState<ReceivableSummaryDto | null>(null);
  const [errorMsg, setErrorMsg] = useState<string | null>(null);

  // New receivable form
  const [description, setDescription] = useState('');
  const [customerName, setCustomerName] = useState('');
  const [amount, setAmount] = useState('');
  const [dueDate, setDueDate] = useState('');

  // Settle form
  const [settleAmount, setSettleAmount] = useState('');
  const [settleAccountId, setSettleAccountId] = useState('');

  const accountsQuery = useListFinancialAccounts();
  const accounts = okData(accountsQuery.data) ?? [];

  const query = useSearchReceivables({
    status: statusFilter || undefined,
    page,
    pageSize: 20
  });
  const data = okData(query.data);

  const handleCreate = async () => {
    setErrorMsg(null);
    try {
      await createReceivable({
        description,
        customerName: customerName || null,
        amount: parseFloat(amount) || 0,
        dueDate: dueDate || new Date().toISOString(),
        establishmentId: null,
        customerId: null,
        categoryId: null,
        installmentNumber: null,
        totalInstallments: null,
        notes: null
      });
      setOpenNew(false);
      setDescription('');
      setCustomerName('');
      setAmount('');
      query.refetch();
    } catch (e) {
      const err = e as { message?: string };
      setErrorMsg(err?.message ?? 'Erro ao criar conta a receber');
    }
  };

  const handleReceive = async () => {
    if (!openReceive || !settleAccountId) return;
    setErrorMsg(null);
    try {
      await receiveReceivable(openReceive.id, {
        accountId: settleAccountId,
        amount: parseFloat(settleAmount) || 0,
        paidAt: null,
        note: null
      });
      setOpenReceive(null);
      setSettleAmount('');
      query.refetch();
      accountsQuery.refetch();
    } catch (e) {
      const err = e as { message?: string };
      setErrorMsg(err?.message ?? 'Erro ao baixar título');
    }
  };

  const handleCancel = async (id: string) => {
    if (!confirm('Deseja realmente cancelar este título?')) return;
    try {
      await cancelReceivable(id, { reason: 'Cancelado pelo usuário' });
      query.refetch();
    } catch (e) {
      const err = e as { message?: string };
      alert(err?.message ?? 'Erro ao cancelar');
    }
  };

  return (
    <PageContainer>
      <PageHeader
        title="Contas a Receber"
        subtitle="Controle de vendas faturadas, crediário e recebíveis pendentes"
        actions={
          <Button variant="contained" startIcon={<AddIcon />} onClick={() => setOpenNew(true)}>
            Novo Título
          </Button>
        }
      />
      <FinanceNav current="a-receber" />

      <Stack spacing={2}>
        <Stack direction={{ xs: 'column', sm: 'row' }} spacing={2}>
          <TextField
            select
            label="Status"
            value={statusFilter}
            onChange={(e) => {
              setStatusFilter(e.target.value);
              setPage(1);
            }}
            sx={{ minWidth: 200 }}
          >
            <MenuItem value="">Todos os status</MenuItem>
            <MenuItem value="Pending">Pendente</MenuItem>
            <MenuItem value="PartiallyReceived">Parcialmente Recebido</MenuItem>
            <MenuItem value="Received">Liquidado / Recebido</MenuItem>
            <MenuItem value="Canceled">Cancelado</MenuItem>
          </TextField>
        </Stack>

        <ResponsiveList<ReceivableSummaryDto>
          rows={data?.items ?? []}
          getRowId={(r) => r.id}
          loading={query.isLoading}
          error={query.isError}
          onRetry={() => query.refetch()}
          columns={[
            {
              field: 'description',
              headerName: 'Descrição',
              render: (r) => (
                <div>
                  <Typography variant="body2" fontWeight={600}>{r.description}</Typography>
                  {r.customerName && <Typography variant="caption" color="text.secondary">{r.customerName}</Typography>}
                </div>
              ),
            },
            {
              field: 'dueDate',
              headerName: 'Vencimento',
              render: (r) => formatDate(r.dueDate),
            },
            {
              field: 'amount',
              headerName: 'Valor Total',
              render: (r) => formatMoney(r.amount),
            },
            {
              field: 'paidAmount',
              headerName: 'Saldo Restante',
              render: (r) => {
                const remaining = r.amount - r.paidAmount;
                return (
                  <Typography variant="body2" fontWeight={600} color={remaining > 0 ? 'warning.main' : 'text.secondary'}>
                    {formatMoney(remaining)}
                  </Typography>
                );
              },
            },
            {
              field: 'status',
              headerName: 'Status',
              render: (r) => {
                const tone = r.status === 'Received' ? 'success' : r.status === 'Canceled' ? 'neutral' : 'warning';
                return <StatusChip label={r.status} tone={tone} />;
              },
            },
            {
              field: 'actions',
              headerName: 'Ações',
              render: (r) => (
                <Stack direction="row" spacing={1}>
                  {r.status !== 'Received' && r.status !== 'Canceled' && (
                    <>
                      <Button
                        size="small"
                        variant="outlined"
                        onClick={() => {
                          setOpenReceive(r);
                          setSettleAmount(String(r.amount - r.paidAmount));
                          setSettleAccountId(accounts[0]?.id ?? '');
                        }}
                      >
                        Baixar
                      </Button>
                      <Button
                        size="small"
                        color="error"
                        onClick={() => handleCancel(r.id)}
                      >
                        Cancelar
                      </Button>
                    </>
                  )}
                </Stack>
              ),
            },
          ]}
          empty={<EmptyState title="Nenhum título a receber encontrado" />}
        />
      </Stack>

      {/* Modal Novo Recebível */}
      <ResponsiveDialog
        open={openNew}
        onClose={() => setOpenNew(false)}
        title="Novo Título a Receber"
        actions={
          <>
            <Button onClick={() => setOpenNew(false)}>Cancelar</Button>
            <Button variant="contained" onClick={handleCreate} disabled={!description || !amount}>Salvar</Button>
          </>
        }
      >
        <Stack spacing={2} sx={{ pt: 1 }}>
          {errorMsg && <Alert severity="error">{errorMsg}</Alert>}
          <TextField
            label="Descrição"
            value={description}
            onChange={(e) => setDescription(e.target.value)}
            placeholder="Ex.: Fatura de prestação de serviços..."
            fullWidth
            required
          />
          <TextField
            label="Nome do Cliente (opcional)"
            value={customerName}
            onChange={(e) => setCustomerName(e.target.value)}
            fullWidth
          />
          <TextField
            label="Valor (R$)"
            type="number"
            value={amount}
            onChange={(e) => setAmount(e.target.value)}
            fullWidth
            required
          />
          <TextField
            label="Data de Vencimento"
            type="date"
            InputLabelProps={{ shrink: true }}
            value={dueDate}
            onChange={(e) => setDueDate(e.target.value)}
            fullWidth
          />
        </Stack>
      </ResponsiveDialog>

      {/* Modal Baixar Recebível */}
      <ResponsiveDialog
        open={!!openReceive}
        onClose={() => setOpenReceive(null)}
        title="Baixar Contas a Receber"
        actions={
          <>
            <Button onClick={() => setOpenReceive(null)}>Cancelar</Button>
            <Button variant="contained" onClick={handleReceive} disabled={!settleAmount || !settleAccountId}>Confirmar Recebimento</Button>
          </>
        }
      >
        <Stack spacing={2} sx={{ pt: 1 }}>
          {errorMsg && <Alert severity="error">{errorMsg}</Alert>}
          <Typography variant="body2">
            Título: <strong>{openReceive?.description}</strong> — Restante: <strong>{formatMoney((openReceive?.amount ?? 0) - (openReceive?.paidAmount ?? 0))}</strong>
          </Typography>
          <TextField
            select
            label="Conta Destino do Crédito"
            value={settleAccountId}
            onChange={(e) => setSettleAccountId(e.target.value)}
            fullWidth
            required
          >
            {accounts.map((acc) => (
              <MenuItem key={acc.id} value={acc.id}>
                {acc.name} ({acc.type})
              </MenuItem>
            ))}
          </TextField>
          <TextField
            label="Valor a Receber (R$)"
            type="number"
            value={settleAmount}
            onChange={(e) => setSettleAmount(e.target.value)}
            fullWidth
            required
          />
        </Stack>
      </ResponsiveDialog>
    </PageContainer>
  );
}
