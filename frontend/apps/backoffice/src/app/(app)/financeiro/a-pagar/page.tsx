'use client';

import Alert from '@mui/material/Alert';
import Button from '@mui/material/Button';
import MenuItem from '@mui/material/MenuItem';
import Stack from '@mui/material/Stack';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import AddIcon from '@mui/icons-material/Add';
import {
  cancelPayable,
  createPayable,
  okData,
  payPayable,
  useListFinancialAccounts,
  useSearchPayables,
  type PayableSummaryDto
} from '@mawi/api-client';
import { EmptyState, PageContainer, PageHeader, ResponsiveDialog, ResponsiveList, StatusChip } from '@mawi/ui';
import { formatDate, formatMoney } from '@mawi/utils';
import { useState } from 'react';
import { FinanceNav } from '@/features/finance/FinanceNav';

export default function ContasAPagarPage() {
  const [statusFilter, setStatusFilter] = useState('');
  const [page, setPage] = useState(1);
  const [openNew, setOpenNew] = useState(false);
  const [openPay, setOpenPay] = useState<PayableSummaryDto | null>(null);
  const [errorMsg, setErrorMsg] = useState<string | null>(null);

  // New payable form
  const [description, setDescription] = useState('');
  const [supplierName, setSupplierName] = useState('');
  const [amount, setAmount] = useState('');
  const [dueDate, setDueDate] = useState('');

  // Settle form
  const [settleAmount, setSettleAmount] = useState('');
  const [settleAccountId, setSettleAccountId] = useState('');

  const accountsQuery = useListFinancialAccounts();
  const accounts = okData(accountsQuery.data) ?? [];

  const query = useSearchPayables({
    status: statusFilter || undefined,
    page,
    pageSize: 20
  });
  const data = okData(query.data);

  const handleCreate = async () => {
    setErrorMsg(null);
    try {
      await createPayable({
        description,
        supplierName: supplierName || null,
        amount: parseFloat(amount) || 0,
        dueDate: dueDate || new Date().toISOString(),
        establishmentId: null,
        supplierId: null,
        categoryId: null,
        installmentNumber: null,
        totalInstallments: null,
        notes: null
      });
      setOpenNew(false);
      setDescription('');
      setSupplierName('');
      setAmount('');
      query.refetch();
    } catch (e) {
      const err = e as { message?: string };
      setErrorMsg(err?.message ?? 'Erro ao criar conta a pagar');
    }
  };

  const handlePay = async () => {
    if (!openPay || !settleAccountId) return;
    setErrorMsg(null);
    try {
      await payPayable(openPay.id, {
        accountId: settleAccountId,
        amount: parseFloat(settleAmount) || 0,
        paidAt: null,
        note: null
      });
      setOpenPay(null);
      setSettleAmount('');
      query.refetch();
      accountsQuery.refetch();
    } catch (e) {
      const err = e as { message?: string };
      setErrorMsg(err?.message ?? 'Erro ao pagar título');
    }
  };

  const handleCancel = async (id: string) => {
    if (!confirm('Deseja realmente cancelar este título?')) return;
    try {
      await cancelPayable(id, { reason: 'Cancelado pelo usuário' });
      query.refetch();
    } catch (e) {
      const err = e as { message?: string };
      alert(err?.message ?? 'Erro ao cancelar');
    }
  };

  return (
    <PageContainer>
      <PageHeader
        title="Contas a Pagar"
        subtitle="Controle de fornecedores, compras de mercadoria e despesas operacionais"
        actions={
          <Button variant="contained" startIcon={<AddIcon />} onClick={() => setOpenNew(true)}>
            Novo Título
          </Button>
        }
      />
      <FinanceNav current="a-pagar" />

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
            <MenuItem value="PartiallyPaid">Parcialmente Pago</MenuItem>
            <MenuItem value="Paid">Liquidado / Pago</MenuItem>
            <MenuItem value="Canceled">Cancelado</MenuItem>
          </TextField>
        </Stack>

        <ResponsiveList<PayableSummaryDto>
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
                  {r.supplierName && <Typography variant="caption" color="text.secondary">{r.supplierName}</Typography>}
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
                  <Typography variant="body2" fontWeight={600} color={remaining > 0 ? 'error.main' : 'text.secondary'}>
                    {formatMoney(remaining)}
                  </Typography>
                );
              },
            },
            {
              field: 'status',
              headerName: 'Status',
              render: (r) => {
                const tone = r.status === 'Paid' ? 'success' : r.status === 'Canceled' ? 'neutral' : 'danger';
                return <StatusChip label={r.status} tone={tone} />;
              },
            },
            {
              field: 'actions',
              headerName: 'Ações',
              render: (r) => (
                <Stack direction="row" spacing={1}>
                  {r.status !== 'Paid' && r.status !== 'Canceled' && (
                    <>
                      <Button
                        size="small"
                        variant="outlined"
                        onClick={() => {
                          setOpenPay(r);
                          setSettleAmount(String(r.amount - r.paidAmount));
                          setSettleAccountId(accounts[0]?.id ?? '');
                        }}
                      >
                        Pagar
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
          empty={<EmptyState title="Nenhum título a pagar encontrado" />}
        />
      </Stack>

      {/* Modal Novo Pagável */}
      <ResponsiveDialog
        open={openNew}
        onClose={() => setOpenNew(false)}
        title="Novo Título a Pagar"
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
            placeholder="Ex.: Fornecedor de Embalagens, Energia Elétrica..."
            fullWidth
            required
          />
          <TextField
            label="Nome do Fornecedor (opcional)"
            value={supplierName}
            onChange={(e) => setSupplierName(e.target.value)}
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

      {/* Modal Pagar */}
      <ResponsiveDialog
        open={!!openPay}
        onClose={() => setOpenPay(null)}
        title="Baixar Contas a Pagar"
        actions={
          <>
            <Button onClick={() => setOpenPay(null)}>Cancelar</Button>
            <Button variant="contained" onClick={handlePay} disabled={!settleAmount || !settleAccountId}>Confirmar Pagamento</Button>
          </>
        }
      >
        <Stack spacing={2} sx={{ pt: 1 }}>
          {errorMsg && <Alert severity="error">{errorMsg}</Alert>}
          <Typography variant="body2">
            Título: <strong>{openPay?.description}</strong> — Restante: <strong>{formatMoney((openPay?.amount ?? 0) - (openPay?.paidAmount ?? 0))}</strong>
          </Typography>
          <TextField
            select
            label="Conta de Origem do Débito"
            value={settleAccountId}
            onChange={(e) => setSettleAccountId(e.target.value)}
            fullWidth
            required
          >
            {accounts.map((acc) => (
              <MenuItem key={acc.id} value={acc.id}>
                {acc.name} ({acc.type}) - Saldo: {formatMoney(acc.balance)}
              </MenuItem>
            ))}
          </TextField>
          <TextField
            label="Valor a Pagar (R$)"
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
