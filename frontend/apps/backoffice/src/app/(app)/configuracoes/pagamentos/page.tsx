'use client';

import Alert from '@mui/material/Alert';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Card from '@mui/material/Card';
import CardContent from '@mui/material/CardContent';
import Divider from '@mui/material/Divider';
import FormControlLabel from '@mui/material/FormControlLabel';
import Grid from '@mui/material/Grid';
import Stack from '@mui/material/Stack';
import Switch from '@mui/material/Switch';
import Tab from '@mui/material/Tab';
import Tabs from '@mui/material/Tabs';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import QrCode2OutlinedIcon from '@mui/icons-material/QrCode2Outlined';
import SecurityOutlinedIcon from '@mui/icons-material/SecurityOutlined';
import {
  ApiError,
  okData,
  savePaymentChannelConfig,
  useListPaymentChannelConfigs,
  type PaymentChannelConfigDto,
} from '@mawi/api-client';
import { ErrorState, LoadingSkeleton, MoneyField, PageContainer, PageHeader, StatusChip, StickyActionBar } from '@mawi/ui';
import { formatMoney } from '@mawi/utils';
import { useQueryClient } from '@tanstack/react-query';
import { useRouter } from 'next/navigation';
import { useEffect, useState } from 'react';

const CHANNELS = [
  { id: 'Storefront', label: 'Loja Virtual / Cardápio' },
  { id: 'Pos', label: 'PDV / Caixa Balcão' },
  { id: 'WhatsApp', label: 'WhatsApp / Venda Manual' },
];

/** F3-FE-07: Configurações de pagamento por canal e conexão de gateway PSP. */
export default function PagamentosConfigPage() {
  const router = useRouter();
  const queryClient = useQueryClient();
  const query = useListPaymentChannelConfigs();
  const configs = okData(query.data) ?? [];

  const [activeChannel, setActiveChannel] = useState('Storefront');
  const [editing, setEditing] = useState<Partial<PaymentChannelConfigDto>>({});
  const [saving, setSaving] = useState(false);
  const [success, setSuccess] = useState(false);
  const [error, setError] = useState<string | null>(null);

  // Simulador de parcelamento
  const [simAmount, setSimAmount] = useState<number>(300);

  const currentConfig = configs.find((c) => c.channel === activeChannel);

  useEffect(() => {
    if (currentConfig) {
      setEditing({ ...currentConfig });
    } else {
      setEditing({
        channel: activeChannel,
        allowPix: true,
        allowCreditCard: true,
        allowBoleto: false,
        allowCash: activeChannel !== 'Storefront',
        allowStoreCredit: true,
        allowCustomerCredit: false,
        maxCreditInstallments: 6,
        maxInstallments: 12,
        maxInstallmentsWithoutInterest: 3,
        monthlyInterestRate: 1.99,
        minInstallmentAmount: 10,
        pixDiscountPercent: 5,
        boletoDiscountPercent: 0,
        boletoDueDays: 3,
        isActive: true,
      });
    }
  }, [activeChannel, currentConfig]);

  if (query.isLoading) return <PageContainer><LoadingSkeleton /></PageContainer>;
  if (query.isError) return <PageContainer><ErrorState onRetry={() => query.refetch()} /></PageContainer>;

  const handleSave = async () => {
    setSaving(true);
    setError(null);
    setSuccess(false);
    try {
      await savePaymentChannelConfig(activeChannel, {
        allowPix: editing.allowPix ?? true,
        allowCreditCard: editing.allowCreditCard ?? true,
        allowBoleto: editing.allowBoleto ?? false,
        allowCash: editing.allowCash ?? false,
        allowStoreCredit: editing.allowStoreCredit ?? true,
        allowCustomerCredit: editing.allowCustomerCredit ?? false,
        maxCreditInstallments: editing.maxCreditInstallments ?? 6,
        maxInstallments: editing.maxInstallments ?? 12,
        maxInstallmentsWithoutInterest: editing.maxInstallmentsWithoutInterest ?? 3,
        monthlyInterestRate: editing.monthlyInterestRate ?? 1.99,
        minInstallmentAmount: editing.minInstallmentAmount ?? 10,
        pixDiscountPercent: editing.pixDiscountPercent ?? 0,
        boletoDiscountPercent: editing.boletoDiscountPercent ?? 0,
        boletoDueDays: editing.boletoDueDays ?? 3,
        isActive: editing.isActive ?? true,
      });
      await queryClient.invalidateQueries();
      setSuccess(true);
    } catch (e) {
      setError(e instanceof ApiError ? e.message : 'Não foi possível salvar as configurações de pagamento.');
    } finally {
      setSaving(false);
    }
  };

  // Cálculo da simulação de parcelas local para prévia imediata
  const pixDiscount = editing.pixDiscountPercent ?? 0;
  const pixValue = simAmount * (1 - pixDiscount / 100);
  const maxInst = Math.max(1, editing.maxInstallments ?? 1);
  const maxNoInterest = Math.min(maxInst, Math.max(1, editing.maxInstallmentsWithoutInterest ?? 1));
  const rateMonthly = (editing.monthlyInterestRate ?? 0) / 100;
  const minAmount = editing.minInstallmentAmount ?? 5;

  const simulationRows = [];
  for (let n = 1; n <= maxInst; n++) {
    let installmentValue = 0;
    let totalWithInterest = simAmount;
    if (n <= maxNoInterest || rateMonthly <= 0) {
      installmentValue = simAmount / n;
    } else {
      totalWithInterest = simAmount * Math.pow(1 + rateMonthly, n);
      installmentValue = totalWithInterest / n;
    }
    if (n > 1 && installmentValue < minAmount) break;
    simulationRows.push({
      installments: n,
      installmentValue,
      total: totalWithInterest,
      hasInterest: n > maxNoInterest && rateMonthly > 0,
    });
  }

  return (
    <PageContainer maxWidth="md">
      <PageHeader
        title="Pagamentos e PSP"
        subtitle="Configure o gateway de pagamentos, taxas, parcelamento e regras por canal."
        onBack={() => router.push('/configuracoes')}
      />

      <Stack spacing={3}>
        {error && <Alert severity="error" onClose={() => setError(null)}>{error}</Alert>}
        {success && <Alert severity="success" onClose={() => setSuccess(false)}>Configurações de pagamento salvas com sucesso!</Alert>}

        {/* Informações do PSP Conectado */}
        <Card variant="outlined">
          <CardContent>
            <Stack direction="row" spacing={1.5} alignItems="center" sx={{ mb: 1 }}>
              <SecurityOutlinedIcon color="primary" />
              <Typography variant="subtitle1" sx={{ fontWeight: 600 }}>Gateway de Pagamento Conectado</Typography>
              <StatusChip label="Ativo (Sandbox / Simulado)" tone="success" />
            </Stack>
            <Typography variant="body2" color="text.secondary" sx={{ mb: 2 }}>
              O processador de pagamentos oficial está configurado para cobranças instantâneas via Pix no padrão Bacen, com confirmação por webhook e reconciliação a cada 10 minutos (RN-PAY-01..03).
            </Typography>
            <Grid container spacing={2}>
              <Grid size={{ xs: 12, sm: 6 }}>
                <TextField
                  fullWidth
                  size="small"
                  label="Provedor Ativo"
                  value="PSP Simulado / Bacen BR Code"
                  disabled
                />
              </Grid>
              <Grid size={{ xs: 12, sm: 6 }}>
                <TextField
                  fullWidth
                  size="small"
                  label="Webhook URL"
                  value="/api/v1/payments/webhooks/simulated"
                  disabled
                />
              </Grid>
            </Grid>
          </CardContent>
        </Card>

        {/* Seleção de Canal */}
        <Box sx={{ borderBottom: 1, borderColor: 'divider' }}>
          <Tabs value={activeChannel} onChange={(_, v) => { setActiveChannel(v); setSuccess(false); setError(null); }}>
            {CHANNELS.map((ch) => (
              <Tab key={ch.id} value={ch.id} label={ch.label} />
            ))}
          </Tabs>
        </Box>

        {/* Formas aceitas no canal */}
        <Card variant="outlined">
          <CardContent>
            <Typography variant="subtitle1" sx={{ fontWeight: 600, mb: 1 }}>
              Formas aceitas em {CHANNELS.find((c) => c.id === activeChannel)?.label}
            </Typography>
            <Grid container spacing={1}>
              <Grid size={{ xs: 12, sm: 6 }}>
                <FormControlLabel
                  control={<Switch checked={Boolean(editing.allowPix)} onChange={(e) => setEditing({ ...editing, allowPix: e.target.checked })} />}
                  label="Pix instantâneo"
                />
              </Grid>
              <Grid size={{ xs: 12, sm: 6 }}>
                <FormControlLabel
                  control={<Switch checked={Boolean(editing.allowCreditCard)} onChange={(e) => setEditing({ ...editing, allowCreditCard: e.target.checked })} />}
                  label="Cartão de Crédito"
                />
              </Grid>
              <Grid size={{ xs: 12, sm: 6 }}>
                <FormControlLabel
                  control={<Switch checked={Boolean(editing.allowCustomerCredit)} onChange={(e) => setEditing({ ...editing, allowCustomerCredit: e.target.checked })} />}
                  label="Crediário / Na conta (cliente cadastrado)"
                />
              </Grid>
              <Grid size={{ xs: 12, sm: 6 }}>
                <FormControlLabel
                  control={<Switch checked={Boolean(editing.allowBoleto)} onChange={(e) => setEditing({ ...editing, allowBoleto: e.target.checked })} />}
                  label="Boleto Bancário"
                />
              </Grid>
              <Grid size={{ xs: 12, sm: 6 }}>
                <FormControlLabel
                  control={<Switch checked={Boolean(editing.allowCash)} onChange={(e) => setEditing({ ...editing, allowCash: e.target.checked })} />}
                  label="Dinheiro em espécie (troco)"
                />
              </Grid>
              <Grid size={{ xs: 12, sm: 6 }}>
                <FormControlLabel
                  control={<Switch checked={Boolean(editing.allowStoreCredit)} onChange={(e) => setEditing({ ...editing, allowStoreCredit: e.target.checked })} />}
                  label="Crédito de loja (trocas e devoluções)"
                />
              </Grid>
            </Grid>
          </CardContent>
        </Card>

        {/* Regras de Parcelamento e Descontos */}
        <Card variant="outlined">
          <CardContent>
            <Typography variant="subtitle1" sx={{ fontWeight: 600, mb: 2 }}>
              Parcelamento e Desconto à Vista
            </Typography>
            <Grid container spacing={2}>
              <Grid size={{ xs: 12, sm: 6 }}>
                <TextField
                  fullWidth
                  type="number"
                  label="Desconto à vista no Pix (%)"
                  value={editing.pixDiscountPercent ?? 0}
                  onChange={(e) => setEditing({ ...editing, pixDiscountPercent: Number(e.target.value) })}
                  helperText="Ex.: 5% de desconto para pagamento imediato no Pix"
                />
              </Grid>
              <Grid size={{ xs: 12, sm: 6 }}>
                <TextField
                  fullWidth
                  type="number"
                  label="Parcelas máximas no cartão"
                  value={editing.maxInstallments ?? 12}
                  onChange={(e) => setEditing({ ...editing, maxInstallments: Number(e.target.value) })}
                  helperText="Limite máximo de parcelas aceitas (1 a 24)"
                />
              </Grid>
              <Grid size={{ xs: 12, sm: 6 }}>
                <TextField
                  fullWidth
                  type="number"
                  label="Parcelas sem juros"
                  value={editing.maxInstallmentsWithoutInterest ?? 3}
                  onChange={(e) => setEditing({ ...editing, maxInstallmentsWithoutInterest: Number(e.target.value) })}
                  helperText="Até quantas parcelas não incide taxa de juros"
                />
              </Grid>
              <Grid size={{ xs: 12, sm: 6 }}>
                <TextField
                  fullWidth
                  type="number"
                  label="Juros mensal após sem juros (%)"
                  value={editing.monthlyInterestRate ?? 1.99}
                  onChange={(e) => setEditing({ ...editing, monthlyInterestRate: Number(e.target.value) })}
                  helperText="Ex.: 1.99% ao mês para as parcelas com acréscimo"
                />
              </Grid>
              <Grid size={{ xs: 12, sm: 6 }}>
                <MoneyField
                  label="Valor mínimo por parcela"
                  value={editing.minInstallmentAmount ?? 10}
                  onChange={(v) => setEditing({ ...editing, minInstallmentAmount: v })}
                  helperText="Parcela não pode ser inferior a este valor"
                />
              </Grid>
              <Grid size={{ xs: 12, sm: 6 }}>
                <TextField
                  fullWidth
                  type="number"
                  label="Vencimento do boleto (dias)"
                  value={editing.boletoDueDays ?? 3}
                  onChange={(e) => setEditing({ ...editing, boletoDueDays: Number(e.target.value) })}
                  helperText="Prazo em dias corridos para expiração do boleto"
                />
              </Grid>
            </Grid>
          </CardContent>
        </Card>

        {/* Prévia do Simulador de Checkout */}
        <Card variant="outlined">
          <CardContent>
            <Stack direction="row" spacing={1} alignItems="center" sx={{ mb: 1 }}>
              <QrCode2OutlinedIcon color="primary" />
              <Typography variant="subtitle1" sx={{ fontWeight: 600 }}>Simulação de Checkout do Cliente</Typography>
            </Stack>
            <Typography variant="body2" color="text.secondary" sx={{ mb: 2 }}>
              Veja como o cliente visualizará os valores no checkout com as regras acima:
            </Typography>
            <Box sx={{ maxWidth: 280, mb: 2 }}>
              <MoneyField label="Valor para simulação" value={simAmount} onChange={setSimAmount} />
            </Box>
            <Divider sx={{ my: 1.5 }} />
            <Stack spacing={1}>
              <Box sx={{ display: 'flex', justifyContent: 'space-between', bgcolor: 'success.50', p: 1, borderRadius: 1 }}>
                <Typography variant="body2" sx={{ fontWeight: 600 }}>
                  Pix à vista {pixDiscount > 0 && `(${pixDiscount}% de desconto)`}:
                </Typography>
                <Typography variant="body2" sx={{ fontWeight: 700, color: 'success.dark' }}>
                  {formatMoney(pixValue)}
                </Typography>
              </Box>
              <Typography variant="caption" color="text.secondary" sx={{ mt: 1 }}>
                Opções no Cartão de Crédito:
              </Typography>
              <Grid container spacing={1}>
                {simulationRows.slice(0, 6).map((row) => (
                  <Grid key={row.installments} size={{ xs: 12, sm: 6 }}>
                    <Box sx={{ display: 'flex', justifyContent: 'space-between', border: 1, borderColor: 'divider', p: 1, borderRadius: 1 }}>
                      <Typography variant="body2">
                        {row.installments}x de {formatMoney(row.installmentValue)}
                      </Typography>
                      <Typography variant="caption" color={row.hasInterest ? 'text.secondary' : 'success.main'} sx={{ fontWeight: 600 }}>
                        {row.hasInterest ? `Total ${formatMoney(row.total)}` : 'Sem juros'}
                      </Typography>
                    </Box>
                  </Grid>
                ))}
              </Grid>
            </Stack>
          </CardContent>
        </Card>
      </Stack>

      <StickyActionBar>
        <Button variant="contained" onClick={handleSave} disabled={saving}>
          {saving ? 'Salvando...' : 'Salvar configurações'}
        </Button>
      </StickyActionBar>
    </PageContainer>
  );
}
