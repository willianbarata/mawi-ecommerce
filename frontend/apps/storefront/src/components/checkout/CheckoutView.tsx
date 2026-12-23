'use client';

import Alert from '@mui/material/Alert';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Card from '@mui/material/Card';
import CardContent from '@mui/material/CardContent';
import CircularProgress from '@mui/material/CircularProgress';
import Container from '@mui/material/Container';
import Divider from '@mui/material/Divider';
import FormControlLabel from '@mui/material/FormControlLabel';
import Radio from '@mui/material/Radio';
import RadioGroup from '@mui/material/RadioGroup';
import Stack from '@mui/material/Stack';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import { ApiError, okData, publicCheckout, publicCheckoutPreview, publicPaymentOptions, type CheckoutPreviewDto, type PaymentOptionsDto } from '@mawi/api-client';
import { EmptyState } from '@mawi/ui';
import { formatMoney } from '@mawi/utils';
import NextLink from 'next/link';
import { useRouter } from 'next/navigation';
import { useEffect, useRef, useState, type ReactNode } from 'react';
import { track } from '@/lib/analytics';
import { getBuyer, type BuyerSession } from '@/lib/browser';
import { t } from '@/lib/i18n';
import { BuyerLogin } from '../account/BuyerLogin';
import { useCart } from '../cart/CartProvider';

type Payment = 'pix' | 'whatsapp';

const onlyDigits = (v: string) => v.replace(/\D/g, '');
const maskCep = (v: string) => onlyDigits(v).slice(0, 8).replace(/^(\d{5})(\d)/, '$1-$2');

interface Form {
  name: string;
  phone: string;
  email: string;
  document: string;
  postalCode: string;
  street: string;
  number: string;
  complement: string;
  neighborhood: string;
  city: string;
  state: string;
}

const EMPTY: Form = { name: '', phone: '', email: '', document: '', postalCode: '', street: '', number: '', complement: '', neighborhood: '', city: '', state: '' };
const EMAIL = /^[^\s@]+@[^\s@]+\.[^\s@]+$/;
const REQUIRED: (keyof Form)[] = ['name', 'phone', 'postalCode', 'street', 'number', 'neighborhood', 'city', 'state'];

/** Checkout de uma página (F4-FE-04): dados, entrega, cupom e pagamento; o resumo vem sempre do servidor. */
export function CheckoutView({ allowWhatsapp }: { allowWhatsapp: boolean }) {
  const router = useRouter();
  const cart = useCart();
  const [form, setForm] = useState<Form>(EMPTY);
  const [shippingRuleId, setShippingRuleId] = useState<string | null>(null);
  const [couponInput, setCouponInput] = useState('');
  const [coupon, setCoupon] = useState<string | null>(null);
  const [options, setOptions] = useState<PaymentOptionsDto | null>(null);
  const [payment, setPayment] = useState<Payment | null>(null);
  const [preview, setPreview] = useState<CheckoutPreviewDto | null>(null);
  const [loading, setLoading] = useState(true);
  const [empty, setEmpty] = useState(false);
  const [submitting, setSubmitting] = useState(false);
  const [placed, setPlaced] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [touched, setTouched] = useState(false);
  const idempotencyKey = useRef(crypto.randomUUID());
  const checkoutTracked = useRef(false);
  const [buyer, setBuyerState] = useState<BuyerSession | null>(null);
  const [showLogin, setShowLogin] = useState(false);

  /** Comprador identificado por código: preenche nome e contato sem apagar o que já foi digitado. */
  const applyBuyer = (session: BuyerSession) => {
    setBuyerState(session);
    setShowLogin(false);
    setForm((f) => ({
      ...f,
      name: f.name || (session.name !== 'Cliente' ? session.name : ''),
      email: f.email || session.email || '',
      phone: f.phone || session.phone || '',
    }));
  };

  useEffect(() => {
    const session = getBuyer(cart.storefrontId);
    if (session) applyBuyer(session);
  }, [cart.storefrontId]);

  const { storefrontId, token } = cart;
  const cep = onlyDigits(form.postalCode);
  const cartVersion = cart.cart?.items.map((i) => `${i.id}:${i.quantity}`).join('|');

  // Só aparecem as formas que a loja pode receber agora (RN-PAY-07); a API recusa as outras.
  useEffect(() => {
    let alive = true;
    const apply = (o: PaymentOptionsDto) => {
      if (!alive) return;
      setOptions(o);
      setPayment(o.pix ? 'pix' : allowWhatsapp ? 'whatsapp' : null);
    };
    publicPaymentOptions()
      .then((r) => apply(okData(r) ?? { pix: false, pixDiscountPercent: 0 }))
      .catch(() => apply({ pix: false, pixDiscountPercent: 0 }));
    return () => {
      alive = false;
    };
  }, [allowWhatsapp]);

  // Resumo recalculado a cada mudança de CEP, frete, cupom ou itens.
  useEffect(() => {
    let alive = true;
    const timer = setTimeout(async () => {
      try {
        const res = okData(
          await publicCheckoutPreview({
            storefrontId,
            sessionToken: token(),
            postalCode: cep.length === 8 ? cep : null,
            shippingRuleId,
            couponCode: coupon,
            paymentMethod: payment,
          }),
        );
        if (!alive || !res) return;
        setPreview(res);
        if (!checkoutTracked.current) {
          checkoutTracked.current = true;
          track({ type: 'begin_checkout', value: res.itemsTotal, items: res.lines.map((l) => ({ id: l.variantId ?? l.itemId, name: l.name, price: l.unitPrice, quantity: l.quantity })) });
        }
        setEmpty(false);
        if (res.shippingOptions.length > 0 && !res.shippingOptions.some((o) => o.ruleId === shippingRuleId)) {
          setShippingRuleId(res.shippingOptions[0]!.ruleId);
        }
      } catch (e) {
        if (alive && e instanceof ApiError && (e.code === 'ecommerce.cart_empty' || e.status === 404)) setEmpty(true);
      } finally {
        if (alive) setLoading(false);
      }
    }, 250);
    return () => {
      alive = false;
      clearTimeout(timer);
    };
  }, [storefrontId, token, cep, shippingRuleId, coupon, payment, cartVersion]);

  const set = (field: keyof Form) => (e: React.ChangeEvent<HTMLInputElement>) =>
    setForm((f) => ({ ...f, [field]: field === 'postalCode' ? maskCep(e.target.value) : field === 'state' ? e.target.value.toUpperCase().slice(0, 2) : e.target.value }));
  const missing = (field: keyof Form) => touched && REQUIRED.includes(field) && !form[field].trim();

  async function submit() {
    setTouched(true);
    setError(null);
    if (REQUIRED.some((f) => !form[f].trim()) || !preview?.shippingRuleId) {
      setError(t('checkout.required'));
      return;
    }
    if (!payment) return;
    if (payment === 'pix' && !EMAIL.test(form.email.trim())) {
      setError(t('checkout.emailInvalid'));
      return;
    }
    setSubmitting(true);
    try {
      const res = okData(
        await publicCheckout({
          storefrontId: cart.storefrontId,
          sessionToken: cart.token(),
          customer: { name: form.name.trim(), phone: onlyDigits(form.phone), email: form.email.trim() || null, document: onlyDigits(form.document) || null },
          address: {
            postalCode: cep,
            street: form.street.trim(),
            number: form.number.trim(),
            complement: form.complement.trim() || null,
            neighborhood: form.neighborhood.trim(),
            city: form.city.trim(),
            state: form.state.trim(),
          },
          shippingRuleId: preview.shippingRuleId,
          couponCode: coupon,
          paymentMethod: payment,
          idempotencyKey: idempotencyKey.current,
        }),
      );
      if (!res) throw new Error();
      window.sessionStorage.setItem(`mawi.order.${res.sessionId}`, JSON.stringify({ number: res.orderNumber, whatsAppUrl: res.whatsAppUrl, pix: res.pixCopyPaste }));
      // Mantém a tela de espera até a página do pedido abrir; o carrinho novo começa em seguida.
      setPlaced(true);
      router.push(`/pedido/${res.sessionId}`);
      cart.reset();
    } catch (e) {
      setError(e instanceof ApiError ? (e.problem.detail ?? e.problem.title ?? t('states.errorTitle')) : t('states.errorTitle'));
      setSubmitting(false);
    }
  }

  const emailMissing = touched && payment === 'pix' && !EMAIL.test(form.email.trim());

  if (loading || placed || !options) {
    return (
      <Box sx={{ display: 'grid', placeItems: 'center', py: 10 }}>
        <CircularProgress />
      </Box>
    );
  }

  if (empty || !preview) {
    return (
      <Container maxWidth="sm" sx={{ py: 6 }}>
        <EmptyState
          title={t('cart.empty')}
          description={t('cart.emptyHint')}
          action={
            <Button component={NextLink} href="/" variant="contained">
              {t('cart.continue')}
            </Button>
          }
        />
      </Container>
    );
  }

  return (
    <Container maxWidth="lg" sx={{ py: { xs: 2, md: 4 } }}>
      <Typography variant="h4" component="h1" fontWeight={700} sx={{ mb: 3 }}>
        {t('checkout.title')}
      </Typography>

      <Box sx={{ display: 'grid', gap: 3, gridTemplateColumns: { xs: '1fr', md: '1.4fr 1fr' }, alignItems: 'start' }}>
        <Stack spacing={3}>
          <Section title={t('checkout.contact')}>
            {!buyer &&
              (showLogin ? (
                <BuyerLogin onLogin={applyBuyer} />
              ) : (
                <Alert severity="info" action={<Button color="inherit" size="small" onClick={() => setShowLogin(true)}>{t('account.verify')}</Button>}>
                  {t('account.checkoutLogin')}
                </Alert>
              ))}
            {buyer && <Typography color="text.secondary">{t('account.loggedAs', { name: buyer.name })}</Typography>}
            <TextField label={t('checkout.name')} value={form.name} onChange={set('name')} error={missing('name')} autoComplete="name" required fullWidth />
            <Stack direction={{ xs: 'column', sm: 'row' }} spacing={2}>
              <TextField label={t('checkout.phone')} value={form.phone} onChange={set('phone')} error={missing('phone')} autoComplete="tel" inputMode="tel" required fullWidth />
              <TextField label={t(payment === 'pix' ? 'checkout.emailRequired' : 'checkout.email')} value={form.email} onChange={set('email')} error={emailMissing} helperText={emailMissing ? t('checkout.emailInvalid') : undefined} required={payment === 'pix'} autoComplete="email" type="email" fullWidth />
            </Stack>
            <TextField label={t('checkout.document')} value={form.document} onChange={set('document')} inputMode="numeric" fullWidth />
          </Section>

          <Section title={t('checkout.delivery')}>
            <Stack direction="row" spacing={2}>
              <TextField label={t('checkout.postalCode')} value={form.postalCode} onChange={set('postalCode')} error={missing('postalCode')} autoComplete="postal-code" inputMode="numeric" required sx={{ maxWidth: 180 }} />
            </Stack>
            <Stack direction={{ xs: 'column', sm: 'row' }} spacing={2}>
              <TextField label={t('checkout.street')} value={form.street} onChange={set('street')} error={missing('street')} autoComplete="address-line1" required fullWidth />
              <TextField label={t('checkout.number')} value={form.number} onChange={set('number')} error={missing('number')} required sx={{ minWidth: 120 }} />
            </Stack>
            <Stack direction={{ xs: 'column', sm: 'row' }} spacing={2}>
              <TextField label={t('checkout.complement')} value={form.complement} onChange={set('complement')} autoComplete="address-line2" fullWidth />
              <TextField label={t('checkout.neighborhood')} value={form.neighborhood} onChange={set('neighborhood')} error={missing('neighborhood')} required fullWidth />
            </Stack>
            <Stack direction="row" spacing={2}>
              <TextField label={t('checkout.city')} value={form.city} onChange={set('city')} error={missing('city')} autoComplete="address-level2" required fullWidth />
              <TextField label={t('checkout.state')} value={form.state} onChange={set('state')} error={missing('state')} autoComplete="address-level1" required sx={{ width: 90 }} />
            </Stack>

            <Typography variant="subtitle2" sx={{ pt: 1 }}>
              {t('checkout.shipping')}
            </Typography>
            {cep.length !== 8 ? (
              <Typography variant="body2" color="text.secondary">
                {t('checkout.shippingHint')}
              </Typography>
            ) : preview.shippingOptions.length === 0 ? (
              <Alert severity="warning">{t('checkout.noShipping')}</Alert>
            ) : (
              <RadioGroup value={preview.shippingRuleId ?? ''} onChange={(e) => setShippingRuleId(e.target.value)}>
                {preview.shippingOptions.map((o) => (
                  <FormControlLabel
                    key={o.ruleId}
                    value={o.ruleId}
                    control={<Radio />}
                    label={
                      <Stack direction="row" spacing={1} sx={{ width: '100%' }}>
                        <span>{o.name}</span>
                        <Typography component="span" color="text.secondary">
                          · {o.estimatedDays > 0 ? t('checkout.days', { days: o.estimatedDays }) : t('checkout.today')}
                        </Typography>
                        <Typography component="span" fontWeight={700} sx={{ ml: 'auto' }}>
                          {o.price === 0 || preview.freeShipping ? t('checkout.free') : formatMoney(o.price)}
                        </Typography>
                      </Stack>
                    }
                    sx={{ mr: 0, '& .MuiFormControlLabel-label': { flex: 1 } }}
                  />
                ))}
              </RadioGroup>
            )}
          </Section>

          <Section title={t('checkout.payment')}>
            {!payment && <Alert severity="warning">{t('checkout.noPayment')}</Alert>}
            <RadioGroup value={payment ?? ''} onChange={(e) => setPayment(e.target.value as Payment)}>
              {options.pix && (
                <FormControlLabel
                  value="pix"
                  control={<Radio />}
                  label={<Option title={t('checkout.pix')} hint={options.pixDiscountPercent > 0 ? t('checkout.pixDiscountHint', { percent: options.pixDiscountPercent.toLocaleString('pt-BR') }) : t('checkout.pixHint')} />}
                />
              )}
              {allowWhatsapp && <FormControlLabel value="whatsapp" control={<Radio />} label={<Option title={t('checkout.whatsapp')} hint={t('checkout.whatsappHint')} />} />}
            </RadioGroup>
          </Section>
        </Stack>

        <Card variant="outlined" sx={{ position: { md: 'sticky' }, top: { md: 96 } }}>
          <CardContent>
            <Typography variant="h6" component="h2" gutterBottom>
              {t('checkout.summary')}
            </Typography>
            <Stack spacing={1}>
              {preview.lines.map((l) => (
                <Stack key={l.lineId ?? `${l.itemId}-${l.variantId}`} direction="row" spacing={1}>
                  <Typography variant="body2" sx={{ flex: 1 }}>
                    {l.quantity}× {l.name}
                    {l.options && (
                      <Typography component="span" variant="caption" color="text.secondary" display="block">
                        {l.options}
                      </Typography>
                    )}
                    {l.promotionName && (
                      <Typography component="span" variant="caption" color="secondary.main" display="block">
                        {l.promotionName}
                      </Typography>
                    )}
                  </Typography>
                  <Typography variant="body2">{formatMoney(l.total)}</Typography>
                </Stack>
              ))}
            </Stack>
            <Divider sx={{ my: 2 }} />

            <Stack direction="row" spacing={1} component="form" onSubmit={(e) => (e.preventDefault(), setCoupon(couponInput.trim() || null))}>
              <TextField size="small" label={t('checkout.coupon')} value={couponInput} onChange={(e) => setCouponInput(e.target.value.toUpperCase())} fullWidth />
              <Button type="submit" variant="outlined">
                {t('checkout.apply')}
              </Button>
            </Stack>
            {coupon && preview.couponError && (
              <Alert severity="warning" sx={{ mt: 1 }}>
                {preview.couponError}
              </Alert>
            )}

            <Stack spacing={0.75} sx={{ mt: 2 }}>
              <Row label={t('checkout.items')} value={formatMoney(preview.itemsTotal)} />
              {preview.couponDiscount > 0 && <Row label={`${t('checkout.discount')} (${preview.couponCode})`} value={`- ${formatMoney(preview.couponDiscount)}`} />}
              {(preview.paymentDiscount ?? 0) > 0 && <Row label={t('checkout.pixDiscount')} value={`- ${formatMoney(preview.paymentDiscount ?? 0)}`} />}
              <Row label={t('checkout.shippingCost')} value={preview.shippingMethodName ? (preview.shippingAmount === 0 ? t('checkout.free') : formatMoney(preview.shippingAmount)) : '—'} />
              <Divider />
              <Row label={t('checkout.total')} value={formatMoney(preview.total)} strong />
            </Stack>

            {error && (
              <Alert severity="error" sx={{ mt: 2 }}>
                {error}
              </Alert>
            )}
            <Button variant="contained" size="large" fullWidth disabled={submitting || !payment} onClick={submit} sx={{ mt: 2, py: 1.5 }}>
              {submitting ? t('checkout.placing') : t('checkout.place')}
            </Button>
            <Typography variant="caption" color="text.secondary" component="p" sx={{ mt: 1.5 }}>
              {t('checkout.privacy')}
            </Typography>
          </CardContent>
        </Card>
      </Box>
    </Container>
  );
}

function Section({ title, children }: { title: string; children: ReactNode }) {
  return (
    <Card variant="outlined">
      <CardContent>
        <Typography variant="h6" component="h2" gutterBottom>
          {title}
        </Typography>
        <Stack spacing={2}>{children}</Stack>
      </CardContent>
    </Card>
  );
}

function Option({ title, hint }: { title: string; hint: string }) {
  return (
    <Box sx={{ py: 0.5 }}>
      <Typography fontWeight={600}>{title}</Typography>
      <Typography variant="body2" color="text.secondary">
        {hint}
      </Typography>
    </Box>
  );
}

function Row({ label, value, strong }: { label: string; value: string; strong?: boolean }) {
  return (
    <Stack direction="row" justifyContent="space-between">
      <Typography fontWeight={strong ? 700 : 400} variant={strong ? 'subtitle1' : 'body2'}>
        {label}
      </Typography>
      <Typography fontWeight={strong ? 800 : 400} variant={strong ? 'subtitle1' : 'body2'}>
        {value}
      </Typography>
    </Stack>
  );
}
