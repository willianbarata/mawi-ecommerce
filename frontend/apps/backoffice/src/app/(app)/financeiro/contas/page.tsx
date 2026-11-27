'use client';

import Alert from '@mui/material/Alert';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import FormControlLabel from '@mui/material/FormControlLabel';
import MenuItem from '@mui/material/MenuItem';
import Stack from '@mui/material/Stack';
import Switch from '@mui/material/Switch';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import AddIcon from '@mui/icons-material/Add';
import SwapHorizIcon from '@mui/icons-material/SwapHoriz';
import {
  createFinancialAccount,
  depositAccount,
  okData,
  useGetAccountStatement,
  useListFinancialAccounts,
  withdrawAccount,
  type FinancialTransactionDto
} from '@orbe/api-client';
import { EmptyState, PageContainer, PageHeader, ResponsiveDialog, ResponsiveList, StatusChip } from '@orbe/ui';
import { formatDateTime, formatMoney } from '@orbe/utils';
import { useState } from 'react';
import { FinanceNav } from '@/features/finance/FinanceNav';

export default function ContasFinanceirasPage() {
  const [selectedAccountId, setSelectedAccountId] = useState<string>('');
  const [openNewAccount, setOpenNewAccount] = useState(false);
  const [openTransaction, setOpenTransaction] = useState(false);
  const [errorMsg, setErrorMsg] = useState<string | null>(null);

  // New account form
  const [accName, setAccName] = useState('');
  const [accType, setAccType] = useState('Bank');
  const [accInitialBalance, setAccInitialBalance] = useState('');
  const [accIsDefault, setAccIsDefault] = useState(false);

  // Transaction form
  const [txKind, setTxKind] = useState<'Deposit' | 'Withdrawal'>('Deposit');
  const [txAmount, setTxAmount] = useState('');
  const [txDescription, setTxDescription] = useState('');

  const accountsQuery = useListFinancialAccounts();
  const accounts = okData(accountsQuery.data) ?? [];

  const activeAccountId = selectedAccountId || accounts[0]?.id || '';
  const statementQuery = useGetAccountStatement(activeAccountId, undefined, { query: { enabled: !!activeAccountId } });
  const statement = okData(statementQuery.data) ?? [];

  const handleCreateAccount = async () => {
    setErrorMsg(null);
    try {
      await createFinancialAccount({
        name: accName,
        type: accType,
        initialBalance: parseFloat(accInitialBalance) || 0,
        isDefault: accIsDefault,
        establishmentId: null,
        bankName: null,
        agency: null,
        accountNumber: null
      });
      setOpenNewAccount(false);
      setAccName('');
      setAccInitialBalance('');
      accountsQuery.refetch();
    } catch (e) {
      const err = e as { message?: string };
      setErrorMsg(err?.message ?? 'Erro ao criar conta');
    }
  };

  const handleExecuteTransaction = async () => {
    if (!activeAccountId) return;
    setErrorMsg(null);
    try {
      const payload = {
        amount: parseFloat(txAmount) || 0,
        description: txDescription || 'Lançamento avulso',
        categoryId: null,
        date: new Date().toISOString()
      };
      if (txKind === 'Deposit') {
        await depositAccount(activeAccountId, payload);
      } else {
        await withdrawAccount(activeAccountId, payload);
      }
      setOpenTransaction(false);
      setTxAmount('');
      setTxDescription('');
      accountsQuery.refetch();
      statementQuery.refetch();
    } catch (e) {
      const err = e as { message?: string };
      setErrorMsg(err?.message ?? 'Erro ao realizar transação');
    }
  };

  return (
    <PageContainer>
      <PageHeader
        title="Contas Financeiras & Extrato"
        subtitle="Gerencie contas correntes, caixas físicos e visualize extratos de lançamentos"
        actions={
          <Stack direction="row" spacing={1}>
            <Button
              variant="outlined"
              startIcon={<SwapHorizIcon />}
              disabled={!activeAccountId}
              onClick={() => setOpenTransaction(true)}
            >
              Lançar Depósito / Saque
            </Button>
            <Button
              variant="contained"
              startIcon={<AddIcon />}
              onClick={() => setOpenNewAccount(true)}
            >
              Nova Conta
            </Button>
          </Stack>
        }
      />
      <FinanceNav current="contas" />

      <Stack spacing={3}>
        <Stack direction={{ xs: 'column', sm: 'row' }} spacing={2} alignItems="center">
          <TextField
            select
            label="Conta Selecionada"
            value={activeAccountId}
            onChange={(e) => setSelectedAccountId(e.target.value)}
            sx={{ minWidth: 280 }}
          >
            {accounts.map((acc) => (
              <MenuItem key={acc.id} value={acc.id}>
                {acc.name} ({acc.type}) - {formatMoney(acc.balance)}
              </MenuItem>
            ))}
          </TextField>
        </Stack>

        <Box>
          <Typography variant="h6" sx={{ mb: 1 }}>Extrato de Lançamentos</Typography>
          <ResponsiveList<FinancialTransactionDto>
            rows={statement}
            getRowId={(r) => r.id}
            loading={statementQuery.isLoading}
            error={statementQuery.isError}
            onRetry={() => statementQuery.refetch()}
            columns={[
              {
                field: 'date',
                headerName: 'Data/Hora',
                render: (r) => formatDateTime(r.date),
              },
              {
                field: 'kind',
                headerName: 'Tipo',
                render: (r) => (
                  <StatusChip
                    label={r.kind === 'Credit' ? 'Crédito' : 'Débito'}
                    tone={r.kind === 'Credit' ? 'success' : 'danger'}
                  />
                ),
              },
              {
                field: 'description',
                headerName: 'Descrição',
                render: (r) => r.description ?? '—',
              },
              {
                field: 'amount',
                headerName: 'Valor',
                render: (r) => (
                  <Typography
                    variant="body2"
                    fontWeight={600}
                    color={r.kind === 'Credit' ? 'success.main' : 'error.main'}
                  >
                    {r.kind === 'Credit' ? '+' : '-'} {formatMoney(r.amount)}
                  </Typography>
                ),
              },
              {
                field: 'balanceAfter',
                headerName: 'Saldo Após',
                render: (r) => formatMoney(r.balanceAfter),
              },
            ]}
            empty={<EmptyState title="Nenhuma transação nesta conta" />}
          />
        </Box>
      </Stack>

      {/* Modal Nova Conta */}
      <ResponsiveDialog
        open={openNewAccount}
        onClose={() => setOpenNewAccount(false)}
        title="Nova Conta Financeira"
        actions={
          <>
            <Button onClick={() => setOpenNewAccount(false)}>Cancelar</Button>
            <Button variant="contained" onClick={handleCreateAccount} disabled={!accName}>Criar</Button>
          </>
        }
      >
        <Stack spacing={2} sx={{ pt: 1 }}>
          {errorMsg && <Alert severity="error">{errorMsg}</Alert>}
          <TextField
            label="Nome da Conta"
            value={accName}
            onChange={(e) => setAccName(e.target.value)}
            placeholder="Ex.: Caixa Balcão, Itaú Principal..."
            fullWidth
            required
          />
          <TextField
            select
            label="Tipo de Conta"
            value={accType}
            onChange={(e) => setAccType(e.target.value)}
            fullWidth
          >
            <MenuItem value="Cash">Caixa Físico</MenuItem>
            <MenuItem value="Bank">Conta Bancária</MenuItem>
            <MenuItem value="Psp">Conta Gateway / PSP</MenuItem>
            <MenuItem value="Wallet">Carteira Digital</MenuItem>
          </TextField>
          <TextField
            label="Saldo Inicial (R$)"
            type="number"
            value={accInitialBalance}
            onChange={(e) => setAccInitialBalance(e.target.value)}
            fullWidth
          />
          <FormControlLabel
            control={<Switch checked={accIsDefault} onChange={(e) => setAccIsDefault(e.target.checked)} />}
            label="Definir como conta padrão do tenant"
          />
        </Stack>
      </ResponsiveDialog>

      {/* Modal Lançamento Depósito / Saque */}
      <ResponsiveDialog
        open={openTransaction}
        onClose={() => setOpenTransaction(false)}
        title="Lançamento Financeiro Avulso"
        actions={
          <>
            <Button onClick={() => setOpenTransaction(false)}>Cancelar</Button>
            <Button variant="contained" onClick={handleExecuteTransaction} disabled={!txAmount}>Lançar</Button>
          </>
        }
      >
        <Stack spacing={2} sx={{ pt: 1 }}>
          {errorMsg && <Alert severity="error">{errorMsg}</Alert>}
          <TextField
            select
            label="Operação"
            value={txKind}
            onChange={(e) => setTxKind(e.target.value as 'Deposit' | 'Withdrawal')}
            fullWidth
          >
            <MenuItem value="Deposit">Depósito / Entrada</MenuItem>
            <MenuItem value="Withdrawal">Saque / Retirada</MenuItem>
          </TextField>
          <TextField
            label="Valor (R$)"
            type="number"
            value={txAmount}
            onChange={(e) => setTxAmount(e.target.value)}
            fullWidth
            required
          />
          <TextField
            label="Descrição / Motivo"
            value={txDescription}
            onChange={(e) => setTxDescription(e.target.value)}
            placeholder="Ex.: Sangria de caixa, Reforço de troco..."
            fullWidth
          />
        </Stack>
      </ResponsiveDialog>
    </PageContainer>
  );
}
