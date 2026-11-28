'use client';

import Alert from '@mui/material/Alert';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Card from '@mui/material/Card';
import CardContent from '@mui/material/CardContent';
import Divider from '@mui/material/Divider';
import Grid from '@mui/material/Grid';
import List from '@mui/material/List';
import ListItem from '@mui/material/ListItem';
import ListItemText from '@mui/material/ListItemText';
import MenuItem from '@mui/material/MenuItem';
import Menu from '@mui/material/Menu';
import Stack from '@mui/material/Stack';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import PrintIcon from '@mui/icons-material/Print';
import ReceiptLongIcon from '@mui/icons-material/ReceiptLong';
import WhatsAppIcon from '@mui/icons-material/WhatsApp';
import PictureAsPdfIcon from '@mui/icons-material/PictureAsPdf';
import {
  ApiError,
  addOrderPayment,
  cancelOrder,
  changeOrderStatus,
  getGetOrderQueryKey,
  getOrderReceipt,
  okData,
  openBlob,
  placeOrder,
  sendOrderReceiptWhatsApp,
  useGetCustomerStoreCredit,
  useGetMeContext,
  useGetOrder,
  type OrderDto,
} from '@orbe/api-client';
import { ErrorState, LoadingSkeleton, MoneyField, PageContainer, PageHeader, ResponsiveDialog, StatusChip, StickyActionBar } from '@orbe/ui';
import { formatDateTime, formatMoney, formatPhone, whatsappLink } from '@orbe/utils';
import { useQueryClient } from '@tanstack/react-query';
import { useParams, useRouter } from 'next/navigation';
import { useState } from 'react';
import { PixPaymentDialog } from '@/features/payments/PixPaymentDialog';
import { ReturnDialog } from '@/features/sales/ReturnDialog';
import { OrderInvoices } from '@/features/fiscal/FiscalScreens';
import { can } from '@/lib/permissions';
import { CHANNEL_LABELS, ORDER_STATUS, PAYMENT_METHODS, PAYMENT_STATUS, SERVICE_TYPES, changeFor, nextSteps } from '@/features/sales/labels';

/** Detalhe do pedido (F3-FE-02): itens, pagamentos, linha do tempo e ações. */
export default function PedidoPage() {
  const { id } = useParams<{ id: string }>();
  const router = useRouter();
  const queryClient = useQueryClient();
  const query = useGetOrder(id);
  const me = okData(useGetMeContext().data);
  const order = okData(query.data);
  const [paying, setPaying] = useState(false);
  const [canceling, setCanceling] = useState(false);
  const [returning, setReturning] = useState(false);
  const [pix, setPix] = useState(false);
  const [sendingWhatsapp, setSendingWhatsapp] = useState(false);
  const [whatsappSuccess, setWhatsappSuccess] = useState<string | null>(null);
  const [receiptAnchor, setReceiptAnchor] = useState<null | HTMLElement>(null);
  const [receiptLoading, setReceiptLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const refresh = (updated?: OrderDto) =>
    updated ? queryClient.setQueryData(getGetOrderQueryKey(id), { data: updated, status: 200, headers: new Headers() }) : queryClient.invalidateQueries({ queryKey: getGetOrderQueryKey(id) });

  const run = async (action: () => Promise<{ data: unknown; status: number }>) => {
    setError(null);
    try {
      const r = await action();
      refresh(r.status === 200 ? (r.data as OrderDto) : undefined);
    } catch (e) {
      setError(e instanceof ApiError ? e.message : 'Não foi possível concluir a ação.');
    }
  };

  const handleDownloadReceipt = async (format: 'thermal' | 'a4') => {
    setReceiptAnchor(null);
    setReceiptLoading(true);
    setError(null);
    try {
      const res = await getOrderReceipt(order!.id, { format });
      const blob = (res as { data?: Blob })?.data;
      if (blob instanceof Blob) {
        openBlob(blob, `recibo-pedido-${order!.number ?? order!.id}-${format}.pdf`);
      } else {
        setError('Não foi possível carregar o arquivo PDF do recibo.');
      }
    } catch (e) {
      setError(e instanceof ApiError ? e.message : 'Não foi possível gerar o recibo.');
    } finally {
      setReceiptLoading(false);
    }
  };

  const handleSendWhatsapp = async (phone: string) => {
    setError(null);
    try {
      await sendOrderReceiptWhatsApp(order!.id, { phone });
      setSendingWhatsapp(false);
      setWhatsappSuccess(`Comprovante enfileirado para envio no WhatsApp (${formatPhone(phone)}).`);
    } catch (e) {
      setError(e instanceof ApiError ? e.message : 'Não foi possível enviar via WhatsApp.');
    }
  };

  if (query.isLoading) return <PageContainer><LoadingSkeleton /></PageContainer>;
  if (!order) return <PageContainer><ErrorState onRetry={() => query.refetch()} /></PageContainer>;

  const status = ORDER_STATUS[order.status];
  const payment = PAYMENT_STATUS[order.paymentStatus];
  const steps = nextSteps(order.status, order.serviceType);
  const quotedParam = typeof window === 'undefined' ? null : new URLSearchParams(window.location.search).get('orcadoEm');
  const quotedTotal = quotedParam ? Number(quotedParam) : null;
  const open = order.status !== 'Canceled' && order.status !== 'Completed' && order.status !== 'Delivered';

  return (
    <PageContainer maxWidth="md">
      <PageHeader
        title={order.number ? `Pedido #${order.number}` : 'Rascunho de pedido'}
        subtitle={`${CHANNEL_LABELS[order.channel] ?? order.channel} · ${SERVICE_TYPES[order.serviceType] ?? order.serviceType} · ${formatDateTime(order.placedAt ?? order.createdAt)}`}
        onBack={() => router.push('/vendas')}
        actions={
          <Stack direction="row" spacing={1} alignItems="center">
            <StatusChip label={status?.label ?? order.status} tone={status?.tone} />
            {order.status !== 'Canceled' && <StatusChip label={payment?.label ?? order.paymentStatus} tone={payment?.tone} />}
            <Button
              size="small"
              variant="outlined"
              startIcon={<ReceiptLongIcon />}
              onClick={(e) => setReceiptAnchor(e.currentTarget)}
              disabled={receiptLoading}
            >
              {receiptLoading ? 'Gerando...' : 'Comprovante'}
            </Button>
            <Menu
              anchorEl={receiptAnchor}
              open={Boolean(receiptAnchor)}
              onClose={() => setReceiptAnchor(null)}
            >
              <MenuItem onClick={() => handleDownloadReceipt('thermal')}>
                <PrintIcon fontSize="small" sx={{ mr: 1 }} /> Cupom térmico (80mm)
              </MenuItem>
              <MenuItem onClick={() => handleDownloadReceipt('a4')}>
                <PictureAsPdfIcon fontSize="small" sx={{ mr: 1 }} /> Documento completo (A4)
              </MenuItem>
            </Menu>
            {order.status !== 'Draft' && (
              <Button
                size="small"
                variant="outlined"
                color="success"
                startIcon={<WhatsAppIcon />}
                onClick={() => setSendingWhatsapp(true)}
              >
                WhatsApp
              </Button>
            )}
          </Stack>
        }
      />
      <Stack spacing={2}>
        {error && <Alert severity="error" onClose={() => setError(null)}>{error}</Alert>}
        {whatsappSuccess && <Alert severity="success" onClose={() => setWhatsappSuccess(null)}>{whatsappSuccess}</Alert>}
        {order.status === 'Canceled' && <Alert severity="warning">Cancelado: {order.cancelReason}</Alert>}
        {quotedTotal !== null && order.status === 'Draft' && (
          <Alert severity="warning">Orçamento vencido: o pedido saiu com os preços de hoje ({formatMoney(order.total)} em vez de {formatMoney(quotedTotal)}). Confirme com o cliente antes de finalizar.</Alert>
        )}

        <Grid container spacing={2}>
          <Grid size={{ xs: 12, md: 7 }}>
            <Card variant="outlined">
              <CardContent>
                <Typography variant="subtitle2" gutterBottom>Itens</Typography>
                <List dense disablePadding>
                  {order.lines.map((l) => (
                    <ListItem key={l.id} disableGutters sx={{ alignItems: 'flex-start' }}>
                      <ListItemText
                        primary={`${l.quantity.toLocaleString('pt-BR')} × ${l.name}`}
                        secondary={[l.sku, l.promotionDiscount > 0 ? `promoção −${formatMoney(l.promotionDiscount)}` : null, l.notes].filter(Boolean).join(' · ') || undefined}
                      />
                      <Typography sx={{ ml: 2, whiteSpace: 'nowrap' }}>{formatMoney(l.gross)}</Typography>
                    </ListItem>
                  ))}
                </List>
                <Divider sx={{ my: 1 }} />
                <Totals order={order} />
              </CardContent>
            </Card>
          </Grid>
          <Grid size={{ xs: 12, md: 5 }}>
            <Stack spacing={2}>
              {order.number && can(me?.permissions, 'fiscal.documents.read') && <OrderInvoices orderId={order.id} canIssue={can(me?.permissions, 'fiscal.documents.issue')} />}
              <Card variant="outlined">
                <CardContent>
                  <Typography variant="subtitle2" gutterBottom>Cliente</Typography>
                  <Typography>{order.customerName ?? 'Consumidor'}</Typography>
                  {order.customerPhone && (
                    <Button size="small" href={whatsappLink(order.customerPhone, `Olá! Sobre o seu pedido #${order.number ?? ''}:`)} target="_blank" rel="noopener" sx={{ px: 0 }}>
                      {formatPhone(order.customerPhone)} · WhatsApp
                    </Button>
                  )}
                  {order.delivery && (
                    <Typography variant="body2" color="text.secondary" sx={{ mt: 1 }}>
                      {order.delivery.street}, {order.delivery.number}{order.delivery.complement ? ` — ${order.delivery.complement}` : ''} · {order.delivery.district}, {order.delivery.city}/{order.delivery.state}
                    </Typography>
                  )}
                  {order.notes && <Alert severity="info" sx={{ mt: 1 }}>{order.notes}</Alert>}
                </CardContent>
              </Card>

              <Card variant="outlined">
                <CardContent>
                  <Typography variant="subtitle2" gutterBottom>Pagamentos</Typography>
                  {order.payments.length === 0 && <Typography variant="body2" color="text.secondary">Nenhum pagamento registrado.</Typography>}
                  {order.payments.map((p) => (
                    <Box key={p.id} sx={{ display: 'flex', justifyContent: 'space-between', py: 0.5 }}>
                      <Typography variant="body2">{PAYMENT_METHODS[p.method] ?? p.method}{p.change > 0 ? ` (troco ${formatMoney(p.change)})` : ''}{paymentReference(p.reference)}</Typography>
                      <Typography variant="body2">{formatMoney(p.amount)}</Typography>
                    </Box>
                  ))}
                  {order.balance > 0 && order.status !== 'Canceled' && (
                    <Typography variant="body2" sx={{ mt: 1, fontWeight: 600 }}>Falta receber: {formatMoney(order.balance)}</Typography>
                  )}
                </CardContent>
              </Card>

              <Card variant="outlined">
                <CardContent>
                  <Typography variant="subtitle2" gutterBottom>Linha do tempo</Typography>
                  {order.history.map((h, i) => (
                    <Box key={i} sx={{ display: 'flex', gap: 1.5, py: 0.5 }}>
                      <Box sx={{ width: 10, height: 10, mt: 0.75, borderRadius: '50%', bgcolor: i === order.history.length - 1 ? 'primary.main' : 'divider', flexShrink: 0 }} />
                      <Box>
                        <Typography variant="body2">{ORDER_STATUS[h.status]?.label ?? h.status}{h.note ? ` — ${h.note}` : ''}</Typography>
                        <Typography variant="caption" color="text.secondary">{formatDateTime(h.at)}</Typography>
                      </Box>
                    </Box>
                  ))}
                </CardContent>
              </Card>
            </Stack>
          </Grid>
        </Grid>
      </Stack>

      {(open || order.status === 'Draft' || (order.balance > 0 && order.status !== 'Canceled') || steps.length > 0 || (order.status !== 'Draft' && order.status !== 'Canceled')) && <StickyActionBar>
        {open && <Button color="error" onClick={() => setCanceling(true)} sx={{ mr: 'auto' }}>Cancelar pedido</Button>}
        {order.status !== 'Draft' && order.status !== 'Canceled' && (
          <Button variant="outlined" onClick={() => setReturning(true)} sx={!open ? { mr: 'auto' } : undefined}>
            Trocar / Devolver
          </Button>
        )}
        {order.status === 'Draft' && <Button variant="contained" onClick={() => run(() => placeOrder(id))}>Finalizar pedido</Button>}
        {order.balance > 0 && order.status !== 'Canceled' && order.status !== 'Draft' && <Button variant="outlined" onClick={() => setPix(true)}>Cobrar no Pix</Button>}
        {order.balance > 0 && order.status !== 'Canceled' && order.status !== 'Draft' && <Button variant={steps.length ? 'outlined' : 'contained'} onClick={() => setPaying(true)}>Receber pagamento</Button>}
        {steps.map((s, i) => (
          <Button key={s.status} variant={i === 0 ? 'contained' : 'outlined'} onClick={() => run(() => changeOrderStatus(id, { status: s.status, note: null }))}>{s.label}</Button>
        ))}
      </StickyActionBar>}

      {paying && <PaymentDialog order={order} onClose={() => setPaying(false)} onDone={(o) => { setPaying(false); refresh(o); }} />}
      {returning && <ReturnDialog order={order} onClose={() => setReturning(false)} onDone={() => { setReturning(false); refresh(); }} />}
      {pix && <PixPaymentDialog orderId={order.id} onClose={() => setPix(false)} onPaid={() => refresh()} />}
      {canceling && <CancelDialog order={order} onClose={() => setCanceling(false)} onDone={(o) => { setCanceling(false); refresh(o); }} />}
      {sendingWhatsapp && (
        <SendWhatsappDialog
          order={order}
          onClose={() => setSendingWhatsapp(false)}
          onSend={handleSendWhatsapp}
        />
      )}
    </PageContainer>
  );
}

/** Referência legível: NSU/comprovante digitado; o id de uma cobrança do PSP vira "via cobrança Pix". */
const paymentReference = (reference?: string | null) =>
  !reference ? '' : /^[0-9a-f]{8}-[0-9a-f]{4}-/i.test(reference) ? ' · via cobrança Pix' : ` · ${reference}`;

const FEE_LABELS: Record<string, string> = { Delivery: 'Taxa de entrega', Service: 'Taxa de serviço', Packaging: 'Embalagem', Other: 'Taxa' };

function Totals({ order }: { order: OrderDto }) {
  const row = (label: string, value: string, strong = false) => (
    <Box sx={{ display: 'flex', justifyContent: 'space-between' }}>
      <Typography variant={strong ? 'subtitle1' : 'body2'} sx={{ fontWeight: strong ? 700 : 400 }}>{label}</Typography>
      <Typography variant={strong ? 'subtitle1' : 'body2'} sx={{ fontWeight: strong ? 700 : 400 }}>{value}</Typography>
    </Box>
  );
  return (
    <Stack spacing={0.5}>
      {row('Itens', formatMoney(order.subtotal))}
      {order.promotionDiscounts > 0 && row('Promoções', `−${formatMoney(order.promotionDiscounts)}`)}
      {order.couponCode && order.couponDiscount > 0 && row(`Cupom ${order.couponCode}`, `−${formatMoney(order.couponDiscount)}`)}
      {order.discountAmount > 0 && row(`Desconto${order.discountReason ? ` (${order.discountReason})` : ''}`, `−${formatMoney(order.discountAmount)}`)}
      {order.fees.map((f, i) => <Box key={i}>{row(f.description ?? FEE_LABELS[f.kind] ?? 'Taxa', formatMoney(f.amount))}</Box>)}
      {row('Total', formatMoney(order.total), true)}
    </Stack>
  );
}

function PaymentDialog({ order, onClose, onDone }: { order: OrderDto; onClose: () => void; onDone: (o: OrderDto) => void }) {
  const [method, setMethod] = useState('Pix');
  const [amount, setAmount] = useState(order.balance);
  const [received, setReceived] = useState<number>(0);
  const [reference, setReference] = useState('');
  const [error, setError] = useState<string | null>(null);
  const change = method === 'Cash' ? changeFor(amount, received || null) : 0;

  const storeCreditQuery = useGetCustomerStoreCredit(order.customerId ?? '', {
    query: { enabled: !!order.customerId },
  });
  const storeCredit = okData(storeCreditQuery.data);
  const storeCreditBalance = storeCredit?.balance ?? 0;

  const save = async () => {
    setError(null);
    if (method === 'StoreCredit' && (!order.customerId || amount > storeCreditBalance)) {
      setError('Saldo insuficiente em crédito da loja.');
      return;
    }
    try {
      const r = okData(await addOrderPayment(order.id, { method, amount, received: method === 'Cash' && received ? received : null, reference: reference || null }));
      if (r) onDone(r);
    } catch (e) {
      setError(e instanceof ApiError ? e.message : 'Não foi possível registrar o pagamento.');
    }
  };

  const isStoreCreditInvalid = method === 'StoreCredit' && (!order.customerId || amount > storeCreditBalance);

  return (
    <ResponsiveDialog open title="Receber pagamento" onClose={onClose} actions={<><Button onClick={onClose}>Voltar</Button><Button variant="contained" onClick={save} disabled={amount <= 0 || isStoreCreditInvalid}>Registrar {formatMoney(amount)}</Button></>}>
      <Stack spacing={2} sx={{ pt: 1, minWidth: { sm: 360 } }}>
        <Typography>Falta receber <b>{formatMoney(order.balance)}</b></Typography>
        <TextField select label="Forma de pagamento" value={method} onChange={(e) => setMethod(e.target.value)}>
          {['Pix', 'Cash', 'CreditCard', 'DebitCard', 'StoreCredit', 'OnAccount', 'Voucher', 'Other'].map((m) => <MenuItem key={m} value={m}>{PAYMENT_METHODS[m]}</MenuItem>)}
        </TextField>
        {method === 'StoreCredit' && (
          !order.customerId ? (
            <Alert severity="warning">Este pedido não está vinculado a um cliente. O crédito da loja só pode ser usado por clientes cadastrados.</Alert>
          ) : (
            <Alert severity="info" action={storeCreditBalance > 0 && <Button size="small" onClick={() => setAmount(Math.min(order.balance, storeCreditBalance))}>Usar máximo</Button>}>
              Saldo disponível: <b>{formatMoney(storeCreditBalance)}</b>
            </Alert>
          )
        )}
        <MoneyField label="Valor deste pagamento" value={amount} onChange={setAmount} helperText="Para dividir em mais de uma forma, registre um valor menor e depois o restante." />
        {method === 'Cash' && <MoneyField label="Valor recebido (para troco)" value={received} onChange={setReceived} helperText={change > 0 ? `Troco: ${formatMoney(change)}` : ' '} />}
        {(method === 'CreditCard' || method === 'DebitCard' || method === 'Pix') && <TextField label="Comprovante / NSU (opcional)" value={reference} onChange={(e) => setReference(e.target.value)} />}
        {error && <Alert severity="error">{error}</Alert>}
      </Stack>
    </ResponsiveDialog>
  );
}

function CancelDialog({ order, onClose, onDone }: { order: OrderDto; onClose: () => void; onDone: (o: OrderDto) => void }) {
  const [reason, setReason] = useState('');
  const [refundOption, setRefundOption] = useState<'refund' | 'store_credit'>('refund');
  const [error, setError] = useState<string | null>(null);
  const save = async () => {
    setError(null);
    try {
      const fullReason = order.paid > 0
        ? `${reason.trim()} [Estorno: ${refundOption === 'store_credit' ? 'Crédito da loja' : 'Devolução/estorno de pagamento'}]`
        : reason.trim();
      const r = okData(await cancelOrder(order.id, { reason: fullReason }));
      if (r) onDone(r);
    } catch (e) {
      setError(e instanceof ApiError ? e.message : 'Não foi possível cancelar.');
    }
  };
  return (
    <ResponsiveDialog
      open
      title={`Cancelar ${order.number ? `pedido #${order.number}` : 'rascunho'}`}
      onClose={onClose}
      actions={
        <>
          <Button onClick={onClose}>Voltar</Button>
          <Button color="error" variant="contained" onClick={save} disabled={!reason.trim()}>
            Cancelar pedido
          </Button>
        </>
      }
    >
      <Stack spacing={2} sx={{ pt: 1, minWidth: { sm: 360 } }}>
        {order.paid > 0 && (
          <Alert severity="warning">
            Este pedido já tem <b>{formatMoney(order.paid)}</b> pagos. O cancelamento estornará a venda, cancelará as cobranças pendentes e liberará o estoque reservado.
          </Alert>
        )}
        {order.paid > 0 && (
          <TextField
            select
            label="Tratamento do valor pago"
            value={refundOption}
            onChange={(e) => setRefundOption(e.target.value as 'refund' | 'store_credit')}
          >
            <MenuItem value="refund">Devolução / Estorno direto ao cliente</MenuItem>
            {order.customerId && <MenuItem value="store_credit">Gerar crédito na loja para o cliente</MenuItem>}
          </TextField>
        )}
        <TextField
          label="Motivo do cancelamento"
          value={reason}
          onChange={(e) => setReason(e.target.value)}
          autoFocus
          placeholder="Ex.: cliente desistiu, item em falta"
        />
        {error && <Alert severity="error">{error}</Alert>}
      </Stack>
    </ResponsiveDialog>
  );
}

function SendWhatsappDialog({
  order,
  onClose,
  onSend,
}: {
  order: OrderDto;
  onClose: () => void;
  onSend: (phone: string) => Promise<void>;
}) {
  const [phone, setPhone] = useState(order.customerPhone ?? '');
  const [loading, setLoading] = useState(false);
  const [err, setErr] = useState<string | null>(null);

  const submit = async () => {
    if (!phone.trim()) {
      setErr('Informe o telefone com DDD.');
      return;
    }
    setLoading(true);
    setErr(null);
    try {
      await onSend(phone.trim());
    } catch (e) {
      setErr(e instanceof ApiError ? e.message : 'Erro ao enfileirar notificação.');
    } finally {
      setLoading(false);
    }
  };

  return (
    <ResponsiveDialog
      open
      title="Enviar comprovante por WhatsApp"
      onClose={onClose}
      actions={
        <>
          <Button onClick={onClose}>Cancelar</Button>
          <Button variant="contained" color="success" onClick={submit} disabled={loading || !phone.trim()}>
            {loading ? 'Enviando...' : 'Enviar no WhatsApp'}
          </Button>
        </>
      }
    >
      <Stack spacing={2} sx={{ pt: 1, minWidth: { sm: 360 } }}>
        <Typography variant="body2" color="text.secondary">
          O resumo formatado do pedido #{order.number ?? order.id.slice(0, 8)} com itens, totais e pagamentos será enviado pelo canal oficial do WhatsApp.
        </Typography>
        <TextField
          label="Telefone do cliente (WhatsApp com DDD)"
          value={phone}
          onChange={(e) => setPhone(e.target.value)}
          placeholder="(11) 98765-4321"
          autoFocus
        />
        {err && <Alert severity="error">{err}</Alert>}
      </Stack>
    </ResponsiveDialog>
  );
}
