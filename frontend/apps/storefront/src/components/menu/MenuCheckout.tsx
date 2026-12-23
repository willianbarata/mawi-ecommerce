'use client';

import AddIcon from '@mui/icons-material/Add';
import DeleteOutlineIcon from '@mui/icons-material/DeleteOutline';
import RemoveIcon from '@mui/icons-material/Remove';
import Alert from '@mui/material/Alert';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Card from '@mui/material/Card';
import CardContent from '@mui/material/CardContent';
import Container from '@mui/material/Container';
import Divider from '@mui/material/Divider';
import FormControlLabel from '@mui/material/FormControlLabel';
import IconButton from '@mui/material/IconButton';
import Radio from '@mui/material/Radio';
import RadioGroup from '@mui/material/RadioGroup';
import Stack from '@mui/material/Stack';
import TextField from '@mui/material/TextField';
import ToggleButton from '@mui/material/ToggleButton';
import ToggleButtonGroup from '@mui/material/ToggleButtonGroup';
import Typography from '@mui/material/Typography';
import { ApiError, placeMenuOrder, previewMenuOrder, okData, type MenuOrderPreviewDto, type PublicMenuDto } from '@mawi/api-client';
import { AddressForm, EmptyState, MoneyField, PhoneField, emptyAddress, type AddressValue } from '@mawi/ui';
import { formatMoney } from '@mawi/utils';
import NextLink from 'next/link';
import { useRouter } from 'next/navigation';
import { useEffect, useMemo, useState } from 'react';
import '@/lib/browser';
import { t } from '@/lib/i18n';
import { bagEstimate, toRequestLines } from '@/lib/menu';
import { useMenuBag } from './useMenuBag';

type ServiceType = 'Delivery' | 'Pickup';

const PAYMENT_LABEL = {
  OnlinePix: 'menu.payOnlinePix',
  CashOnDelivery: 'menu.payCash',
  CardOnDelivery: 'menu.payCard',
  PixOnDelivery: 'menu.payPixOnDelivery',
} as const;

function problem(e: unknown): string {
  return e instanceof ApiError ? (e.problem.detail ?? e.problem.title ?? t('states.errorTitle')) : t('states.errorTitle');
}

function addressReady(a: AddressValue): boolean {
  return a.zipCode.replace(/\D/g, '').length === 8 && !!a.street.trim() && !!a.number.trim() && !!a.district.trim();
}

/** Checkout do cardápio (F5-FE-03): entrega ou retirada, endereço, pagamento na entrega com troco ou Pix, agendamento. */
export function MenuCheckout({ menu, host }: { menu: PublicMenuDto; host: string }) {
  const router = useRouter();
  const { bag, ready, setQuantity, clear } = useMenuBag(host);
  const [type, setType] = useState<ServiceType>(menu.deliveryAvailable ? 'Delivery' : 'Pickup');
  const [address, setAddress] = useState<AddressValue>(emptyAddress);
  const [name, setName] = useState('');
  const [phone, setPhone] = useState('');
  const [email, setEmail] = useState('');
  const [payment, setPayment] = useState(menu.paymentMethods[0] ?? 'CashOnDelivery');
  const [changeFor, setChangeFor] = useState<number | null>(null);
  const [notes, setNotes] = useState('');
  const [coupon, setCoupon] = useState('');
  const [appliedCoupon, setAppliedCoupon] = useState<string | null>(null);
  const [schedule, setSchedule] = useState(!menu.isOpen && menu.allowScheduling);
  const [scheduledFor, setScheduledFor] = useState('');
  const [preview, setPreview] = useState<MenuOrderPreviewDto | null>(null);
  const [previewError, setPreviewError] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [sending, setSending] = useState(false);
  const [key] = useState(() => crypto.randomUUID());

  const lines = useMemo(() => toRequestLines(bag), [bag]);
  const deliveryAddress = type === 'Delivery' && addressReady(address) ? address : null;
  const scheduledIso = schedule && scheduledFor ? new Date(scheduledFor).toISOString() : null;

  // Resumo sempre calculado no servidor (itens, complementos, taxa da área, cupom, total).
  useEffect(() => {
    if (!ready || lines.length === 0) return;
    let alive = true;
    const timer = setTimeout(async () => {
      try {
        const res = okData(
          await previewMenuOrder({
            type,
            lines,
            address: deliveryAddress
              ? { postalCode: deliveryAddress.zipCode, street: deliveryAddress.street, number: deliveryAddress.number, complement: deliveryAddress.complement || null, district: deliveryAddress.district, city: deliveryAddress.city, state: deliveryAddress.state, reference: deliveryAddress.reference || null }
              : null,
            couponCode: appliedCoupon,
            scheduledFor: scheduledIso,
          }),
        );
        if (alive && res) {
          setPreview(res);
          setPreviewError(null);
        }
      } catch (e) {
        if (alive) setPreviewError(problem(e));
      }
    }, 350);
    return () => {
      alive = false;
      clearTimeout(timer);
    };
  }, [ready, lines, type, deliveryAddress?.zipCode, deliveryAddress?.number, deliveryAddress?.district, deliveryAddress?.street, appliedCoupon, scheduledIso]); // eslint-disable-line react-hooks/exhaustive-deps

  if (ready && bag.length === 0) {
    return (
      <Container maxWidth="sm" sx={{ py: 6 }}>
        <EmptyState
          title={t('menu.bagEmpty')}
          action={
            <Button component={NextLink} href="/cardapio" variant="contained">
              {t('menu.open')}
            </Button>
          }
        />
      </Container>
    );
  }

  const outOfArea = type === 'Delivery' && preview?.delivery && !preview.delivery.deliverable;
  const total = preview?.total ?? bagEstimate(bag);
  const phoneOk = phone.replace(/\D/g, '').length >= 10;
  const emailOk = payment !== 'OnlinePix' || /^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(email.trim());
  const canSend =
    !sending && !!preview && !previewError && !outOfArea && !preview.belowMinimum && name.trim().length > 1 && phoneOk && emailOk && (type === 'Pickup' || !!deliveryAddress) && (!schedule || !!scheduledFor);

  const place = async () => {
    setSending(true);
    setError(null);
    try {
      const res = okData(
        await placeMenuOrder({
          type,
          lines,
          customer: { name: name.trim(), phone, email: email.trim() || null },
          address: deliveryAddress
            ? { postalCode: deliveryAddress.zipCode, street: deliveryAddress.street, number: deliveryAddress.number, complement: deliveryAddress.complement || null, district: deliveryAddress.district, city: deliveryAddress.city, state: deliveryAddress.state, reference: deliveryAddress.reference || null }
            : null,
          paymentMethod: payment,
          changeFor: payment === 'CashOnDelivery' ? changeFor : null,
          couponCode: appliedCoupon,
          notes: notes.trim() || null,
          scheduledFor: scheduledIso,
          idempotencyKey: key,
        }),
      );
      if (res) {
        clear();
        router.push(`/cardapio/pedido/${res.token}`);
      }
    } catch (e) {
      setError(problem(e));
      setSending(false);
    }
  };

  return (
    <Container maxWidth="sm" sx={{ py: 3, pb: 14 }}>
      <Typography variant="h5" component="h1" fontWeight={700} gutterBottom>
        {t('menu.checkoutTitle')}
      </Typography>
      <Stack spacing={2}>
        <Card variant="outlined">
          <CardContent>
            <Typography variant="subtitle1" fontWeight={700} gutterBottom>
              {t('menu.bag')}
            </Typography>
            <Stack divider={<Divider flexItem />} spacing={1}>
              {bag.map((l, i) => {
                const priced = preview?.lines.length === bag.length ? preview.lines[i] : undefined;
                return (
                  <Stack key={l.key} direction="row" spacing={1} alignItems="center">
                    <Box sx={{ flex: 1, minWidth: 0 }}>
                      <Typography fontWeight={600}>{l.name}</Typography>
                      {l.options && (
                        <Typography variant="body2" color="text.secondary">
                          {l.options}
                        </Typography>
                      )}
                      {l.notes && (
                        <Typography variant="caption" color="text.secondary">
                          {l.notes}
                        </Typography>
                      )}
                    </Box>
                    <IconButton size="small" aria-label={l.quantity > 1 ? t('menu.decrease', { name: l.name }) : t('menu.remove', { name: l.name })} onClick={() => setQuantity(l.key, l.quantity - 1)}>
                      {l.quantity > 1 ? <RemoveIcon fontSize="small" /> : <DeleteOutlineIcon fontSize="small" />}
                    </IconButton>
                    <Typography sx={{ minWidth: 20, textAlign: 'center' }}>{l.quantity}</Typography>
                    <IconButton size="small" aria-label={t('menu.increase', { name: l.name })} onClick={() => setQuantity(l.key, l.quantity + 1)}>
                      <AddIcon fontSize="small" />
                    </IconButton>
                    <Typography sx={{ minWidth: 72, textAlign: 'right' }}>{formatMoney(priced?.total ?? l.unitEstimate * l.quantity)}</Typography>
                  </Stack>
                );
              })}
            </Stack>
          </CardContent>
        </Card>

        <Card variant="outlined">
          <CardContent>
            <Typography variant="subtitle1" fontWeight={700} gutterBottom>
              {t('menu.howToReceive')}
            </Typography>
            <ToggleButtonGroup exclusive fullWidth value={type} onChange={(_, v: ServiceType | null) => v && setType(v)}>
              <ToggleButton value="Delivery" disabled={!menu.deliveryAvailable}>
                {t('menu.delivery')}
              </ToggleButton>
              <ToggleButton value="Pickup" disabled={!menu.pickupAvailable}>
                {t('menu.pickup')}
              </ToggleButton>
            </ToggleButtonGroup>
            {type === 'Delivery' && (
              <Box sx={{ mt: 2 }}>
                <AddressForm value={address} onChange={setAddress} />
                {outOfArea && <Alert severity="warning" sx={{ mt: 1 }}>{t('menu.outOfArea')}</Alert>}
                {preview?.delivery?.deliverable && preview.delivery.areaName && (
                  <Typography variant="body2" color="text.secondary" sx={{ mt: 1 }}>
                    {t('menu.deliveryArea', { area: preview.delivery.areaName })} · {t('menu.eta', { min: preview.etaMinMinutes, max: preview.etaMaxMinutes })}
                  </Typography>
                )}
              </Box>
            )}
            {menu.allowScheduling && (
              <Box sx={{ mt: 2 }}>
                <Typography variant="subtitle2">{t('menu.when')}</Typography>
                <RadioGroup row value={schedule ? 'later' : 'now'} onChange={(e) => setSchedule(e.target.value === 'later')}>
                  <FormControlLabel value="now" control={<Radio />} label={t('menu.asap')} disabled={!menu.isOpen} />
                  <FormControlLabel value="later" control={<Radio />} label={t('menu.scheduleFor')} />
                </RadioGroup>
                {schedule && <TextField type="datetime-local" fullWidth value={scheduledFor} onChange={(e) => setScheduledFor(e.target.value)} slotProps={{ inputLabel: { shrink: true } }} label={t('menu.scheduleFor')} />}
              </Box>
            )}
          </CardContent>
        </Card>

        <Card variant="outlined">
          <CardContent>
            <Typography variant="subtitle1" fontWeight={700} gutterBottom>
              {t('menu.you')}
            </Typography>
            <Stack spacing={2}>
              <TextField label={t('menu.name')} value={name} onChange={(e) => setName(e.target.value)} autoComplete="name" required />
              <PhoneField label={t('menu.phone')} value={phone} onChange={setPhone} required />
            </Stack>
          </CardContent>
        </Card>

        <Card variant="outlined">
          <CardContent>
            <Typography variant="subtitle1" fontWeight={700} gutterBottom>
              {t('menu.payment')}
            </Typography>
            <RadioGroup value={payment} onChange={(e) => setPayment(e.target.value)}>
              {menu.paymentMethods.map((m) => (
                <FormControlLabel key={m} value={m} control={<Radio />} label={t(PAYMENT_LABEL[m as keyof typeof PAYMENT_LABEL] ?? 'menu.payment')} />
              ))}
            </RadioGroup>
            {payment === 'OnlinePix' && <TextField label={t('menu.emailForPix')} value={email} onChange={(e) => setEmail(e.target.value)} type="email" autoComplete="email" required fullWidth sx={{ mt: 1 }} />}
            {payment === 'CashOnDelivery' && (
              <MoneyField label={t('menu.changeFor')} helperText={t('menu.changeHint')} value={changeFor ?? 0} onChange={(v) => setChangeFor(v > 0 ? v : null)} sx={{ mt: 1 }} fullWidth />
            )}
            <TextField label={t('menu.orderNotes')} value={notes} onChange={(e) => setNotes(e.target.value.slice(0, 300))} multiline minRows={2} fullWidth sx={{ mt: 2 }} />
            <Stack direction="row" spacing={1} sx={{ mt: 2 }}>
              <TextField label={t('menu.coupon')} value={coupon} onChange={(e) => setCoupon(e.target.value.toUpperCase())} size="small" sx={{ flex: 1 }} />
              <Button variant="outlined" onClick={() => setAppliedCoupon(coupon.trim() || null)}>
                {t('menu.applyCoupon')}
              </Button>
            </Stack>
            {preview?.couponError && <Alert severity="warning" sx={{ mt: 1 }}>{preview.couponError}</Alert>}
          </CardContent>
        </Card>

        <Card variant="outlined">
          <CardContent>
            <Stack spacing={0.5}>
              <Row label={t('menu.subtotal')} value={formatMoney(preview?.itemsTotal ?? bagEstimate(bag))} />
              {(preview?.discount ?? 0) > 0 && <Row label={t('menu.discount')} value={`− ${formatMoney(preview!.discount)}`} />}
              {type === 'Delivery' && <Row label={t('menu.deliveryFee')} value={preview?.delivery?.deliverable ? (preview.deliveryFee > 0 ? formatMoney(preview.deliveryFee) : t('menu.free')) : '—'} />}
              <Divider sx={{ my: 1 }} />
              <Row label={t('menu.total')} value={formatMoney(total)} strong />
            </Stack>
            {preview?.belowMinimum && <Alert severity="info" sx={{ mt: 1 }}>{t('menu.belowMinimum', { value: formatMoney(preview.minimumOrder - preview.itemsTotal) })}</Alert>}
            {previewError && <Alert severity="error" sx={{ mt: 1 }}>{previewError}</Alert>}
            {error && <Alert severity="error" sx={{ mt: 1 }}>{error}</Alert>}
          </CardContent>
        </Card>
      </Stack>

      <Box sx={{ position: 'fixed', left: 0, right: 0, bottom: 0, zIndex: 3, p: 1.5, pb: 'calc(12px + env(safe-area-inset-bottom))', bgcolor: 'background.paper', borderTop: 1, borderColor: 'divider' }}>
        <Container maxWidth="sm" disableGutters>
          <Button variant="contained" size="large" fullWidth disabled={!canSend} onClick={place}>
            {sending ? t('menu.placing') : t('menu.place', { total: formatMoney(total) })}
          </Button>
        </Container>
      </Box>
    </Container>
  );
}

function Row({ label, value, strong }: { label: string; value: string; strong?: boolean }) {
  return (
    <Stack direction="row" justifyContent="space-between">
      <Typography fontWeight={strong ? 700 : 400}>{label}</Typography>
      <Typography fontWeight={strong ? 700 : 400}>{value}</Typography>
    </Stack>
  );
}
