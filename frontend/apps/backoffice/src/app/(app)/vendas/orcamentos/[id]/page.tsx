'use client';

import Alert from '@mui/material/Alert';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Card from '@mui/material/Card';
import CardContent from '@mui/material/CardContent';
import Divider from '@mui/material/Divider';
import List from '@mui/material/List';
import ListItem from '@mui/material/ListItem';
import ListItemText from '@mui/material/ListItemText';
import Stack from '@mui/material/Stack';
import Typography from '@mui/material/Typography';
import PictureAsPdfIcon from '@mui/icons-material/PictureAsPdf';
import WhatsAppIcon from '@mui/icons-material/WhatsApp';
import TextField from '@mui/material/TextField';
import { ApiError, convertQuote, getGetQuoteQueryKey, getQuotePdf, okData, openBlob, rejectQuote, sendQuoteWhatsApp, useGetMeContext, useGetQuote } from '@orbe/api-client';
import { ErrorState, LoadingSkeleton, PageContainer, PageHeader, ResponsiveDialog, StatusChip, StickyActionBar } from '@orbe/ui';
import { formatMoney, formatPhone, whatsappLink } from '@orbe/utils';
import { useQueryClient } from '@tanstack/react-query';
import { useParams, useRouter } from 'next/navigation';
import { useState } from 'react';
import { dateOnly, quoteStatus, quoteWhatsappText } from '@/features/sales/labels';

export default function OrcamentoPage() {
  const { id } = useParams<{ id: string }>();
  const router = useRouter();
  const queryClient = useQueryClient();
  const query = useGetQuote(id);
  const quote = okData(query.data);
  const company = okData(useGetMeContext().data)?.tenantName ?? 'nossa loja';
  const [error, setError] = useState<string | null>(null);
  const [sendingWhatsapp, setSendingWhatsapp] = useState(false);
  const [whatsappSuccess, setWhatsappSuccess] = useState<string | null>(null);
  const [phoneInput, setPhoneInput] = useState('');
  const [sendingLoading, setSendingLoading] = useState(false);

  if (query.isLoading) return <PageContainer><LoadingSkeleton /></PageContainer>;
  if (!quote) return <PageContainer><ErrorState onRetry={() => query.refetch()} /></PageContainer>;

  const s = quoteStatus(quote.status, quote.expired);
  const open = quote.status === 'Open';

  const sendDirectWhatsapp = async () => {
    const targetPhone = phoneInput.trim() || quote.customerPhone;
    if (!targetPhone) {
      setError('Informe o número de WhatsApp do cliente.');
      return;
    }
    setSendingLoading(true);
    setError(null);
    try {
      await sendQuoteWhatsApp(id, { phone: targetPhone });
      setSendingWhatsapp(false);
      setWhatsappSuccess(`Orçamento #${quote.number} enfileirado para envio no WhatsApp (${formatPhone(targetPhone)}).`);
    } catch (e) {
      setError(e instanceof ApiError ? e.message : 'Não foi possível enviar o orçamento pelo WhatsApp.');
    } finally {
      setSendingLoading(false);
    }
  };

  const pdf = async () => {
    try {
      const file = okData(await getQuotePdf(id));
      if (file) openBlob(file, `orcamento-${quote.number}.pdf`);
    } catch (e) {
      setError(e instanceof ApiError ? e.message : 'Não foi possível gerar o PDF.');
    }
  };

  const convert = async () => {
    setError(null);
    try {
      const result = okData(await convertQuote(id, { channel: 'Phone', serviceType: 'Pickup' }));
      if (!result) return;
      router.push(result.repriced ? `/vendas/${result.order.id}?orcadoEm=${result.quotedTotal}` : `/vendas/${result.order.id}`);
    } catch (e) {
      setError(e instanceof ApiError ? e.message : 'Não foi possível converter.');
    }
  };

  const reject = async () => {
    try {
      await rejectQuote(id);
      await queryClient.invalidateQueries({ queryKey: getGetQuoteQueryKey(id) });
    } catch (e) {
      setError(e instanceof ApiError ? e.message : 'Não foi possível recusar.');
    }
  };

  return (
    <PageContainer maxWidth="md">
      <PageHeader
        title={`Orçamento #${quote.number}`}
        subtitle={`Válido até ${dateOnly(quote.validUntil)}`}
        onBack={() => router.push('/vendas/orcamentos')}
        actions={<StatusChip label={s.label} tone={s.tone} />}
      />
      <Stack spacing={2}>
        {error && <Alert severity="error" onClose={() => setError(null)}>{error}</Alert>}
        {whatsappSuccess && <Alert severity="success" onClose={() => setWhatsappSuccess(null)}>{whatsappSuccess}</Alert>}
        {quote.expired && open && <Alert severity="warning">Este orçamento venceu. Ao converter, os preços serão recalculados com os valores de hoje.</Alert>}
        {quote.orderId && <Alert severity="success" action={<Button onClick={() => router.push(`/vendas/${quote.orderId}`)}>Ver pedido</Button>}>Convertido em pedido.</Alert>}

        <Card variant="outlined">
          <CardContent>
            <Typography variant="subtitle2">Cliente</Typography>
            <Typography>{quote.customerName ?? '—'}{quote.customerPhone ? ` · ${formatPhone(quote.customerPhone)}` : ''}</Typography>
          </CardContent>
        </Card>

        <Card variant="outlined">
          <CardContent>
            <List dense disablePadding>
              {quote.lines.map((l, i) => (
                <ListItem key={i} disableGutters>
                  <ListItemText primary={`${l.quantity.toLocaleString('pt-BR')} × ${l.name}`} secondary={`${formatMoney(l.unitPrice)} cada${l.promotionDiscount > 0 ? ` · promoção −${formatMoney(l.promotionDiscount)}` : ''}`} />
                  <Typography>{formatMoney(l.total)}</Typography>
                </ListItem>
              ))}
            </List>
            <Divider sx={{ my: 1 }} />
            {[
              ['Itens', formatMoney(quote.subtotal - quote.promotionDiscounts)],
              ...(quote.discountAmount > 0 ? [['Desconto', `−${formatMoney(quote.discountAmount)}`]] : []),
              ...(quote.deliveryFee > 0 ? [['Entrega', formatMoney(quote.deliveryFee)]] : []),
            ].map(([label, value]) => (
              <Box key={label} sx={{ display: 'flex', justifyContent: 'space-between' }}><Typography variant="body2">{label}</Typography><Typography variant="body2">{value}</Typography></Box>
            ))}
            <Box sx={{ display: 'flex', justifyContent: 'space-between', mt: 0.5 }}><Typography sx={{ fontWeight: 700 }}>Total</Typography><Typography sx={{ fontWeight: 700 }}>{formatMoney(quote.total)}</Typography></Box>
          </CardContent>
        </Card>

        {(quote.conditions || quote.notes) && (
          <Card variant="outlined">
            <CardContent>
              {quote.conditions && <><Typography variant="subtitle2">Condições</Typography><Typography variant="body2" sx={{ mb: 1 }}>{quote.conditions}</Typography></>}
              {quote.notes && <><Typography variant="subtitle2">Observações</Typography><Typography variant="body2">{quote.notes}</Typography></>}
            </CardContent>
          </Card>
        )}
      </Stack>

      <StickyActionBar>
        <Button startIcon={<PictureAsPdfIcon />} onClick={pdf} sx={{ mr: { sm: 'auto' } }}>PDF</Button>
        <Button
          startIcon={<WhatsAppIcon />}
          color="success"
          onClick={() => {
            setPhoneInput(quote.customerPhone ?? '');
            setSendingWhatsapp(true);
          }}
        >
          Enviar WhatsApp
        </Button>
        {quote.customerPhone && (
          <Button href={whatsappLink(quote.customerPhone, quoteWhatsappText(quote, company, formatMoney, dateOnly))} target="_blank" rel="noopener">
            Abrir Web
          </Button>
        )}
        {open && <Button color="inherit" onClick={reject}>Recusado</Button>}
        {open && <Button variant="contained" onClick={convert}>Converter em pedido</Button>}
      </StickyActionBar>

      {sendingWhatsapp && (
        <ResponsiveDialog
          open
          title="Disparar orçamento por WhatsApp"
          onClose={() => setSendingWhatsapp(false)}
          actions={
            <>
              <Button onClick={() => setSendingWhatsapp(false)}>Cancelar</Button>
              <Button
                variant="contained"
                color="success"
                onClick={sendDirectWhatsapp}
                disabled={sendingLoading || (!phoneInput.trim() && !quote.customerPhone)}
              >
                {sendingLoading ? 'Enviando...' : 'Enviar pelo WhatsApp'}
              </Button>
            </>
          }
        >
          <Stack spacing={2} sx={{ pt: 1, minWidth: { sm: 360 } }}>
            <Typography variant="body2" color="text.secondary">
              Os itens, totais e condições do orçamento #{quote.number} serão enviados pelo canal oficial do WhatsApp configurado na plataforma.
            </Typography>
            <TextField
              label="Número do WhatsApp com DDD"
              value={phoneInput}
              onChange={(e) => setPhoneInput(e.target.value)}
              placeholder="(11) 98765-4321"
              autoFocus
            />
          </Stack>
        </ResponsiveDialog>
      )}
    </PageContainer>
  );
}
