'use client';

import MapIcon from '@mui/icons-material/Map';
import PhoneIcon from '@mui/icons-material/Phone';
import Alert from '@mui/material/Alert';
import Button from '@mui/material/Button';
import Card from '@mui/material/Card';
import CardActions from '@mui/material/CardActions';
import CardContent from '@mui/material/CardContent';
import Chip from '@mui/material/Chip';
import Stack from '@mui/material/Stack';
import Typography from '@mui/material/Typography';
import { completeMyDelivery, dispatchMyDelivery, okData, useGetMyCourierProfile, useListMyDeliveries } from '@orbe/api-client';
import { EmptyState, LoadingSkeleton, PageHeader } from '@orbe/ui';
import { formatMoney } from '@orbe/utils';
import { useTranslations } from 'next-intl';
import { useState } from 'react';
import { apiMessage } from '@/features/storefront/store';
import { mapsUrl, toCollect } from './board';

/** App do entregador (F5-FE-06): só as entregas dele, rota no mapa, "saí" e "entreguei" com o valor a receber. */
export function CourierDeliveries() {
  const t = useTranslations('food');
  const profile = useGetMyCourierProfile({ query: { retry: false } });
  const query = useListMyDeliveries({ query: { refetchInterval: 10000, enabled: profile.isSuccess } });
  const deliveries = okData(query.data) ?? [];
  const [error, setError] = useState<string | null>(null);

  if (profile.isLoading) return <LoadingSkeleton />;
  if (profile.isError) return <Alert severity="warning">{t('notCourier')}</Alert>;

  const run = async (call: () => Promise<unknown>) => {
    setError(null);
    try {
      await call();
      await query.refetch();
    } catch (e) {
      setError(apiMessage(e, t('empty')));
    }
  };

  return (
    <Stack spacing={2}>
      <PageHeader title={t('courierApp')} subtitle={okData(profile.data)?.name} />
      {error && <Alert severity="error">{error}</Alert>}
      {deliveries.length === 0 && <EmptyState title={t('myDeliveriesEmpty')} />}
      {deliveries.map((o) => {
        const collect = toCollect(o);
        return (
          <Card key={o.id} variant="outlined" sx={{ opacity: o.status === 'Completed' ? 0.6 : 1 }}>
            <CardContent>
              <Stack direction="row" alignItems="center" spacing={1}>
                <Typography variant="h6" sx={{ flex: 1 }}>
                  #{o.number} · {o.customerName}
                </Typography>
                <Chip size="small" label={t(o.status === 'OutForDelivery' ? 'columnOutForDelivery' : o.status === 'Completed' ? 'columnDone' : o.status === 'Ready' ? 'columnReady' : 'columnPreparing')} />
              </Stack>
              {o.address && (
                <Typography sx={{ mt: 1 }}>
                  {o.address.street}, {o.address.number}
                  {o.address.complement ? ` — ${o.address.complement}` : ''} · {o.address.district}
                  {o.address.reference ? ` · ${t('reference', { reference: o.address.reference })}` : ''}
                </Typography>
              )}
              <Typography variant="body2" color="text.secondary">
                {o.lines.map((l) => `${l.quantity}x ${l.name}`).join(', ')}
              </Typography>
              {collect > 0 ? (
                <Alert severity="warning" sx={{ mt: 1 }}>
                  {t('collect', { value: formatMoney(collect), method: t(`payment.${o.paymentMethod as 'OnlinePix'}`) })}
                  {o.changeFor ? ` · ${t('changeFor', { value: formatMoney(o.changeFor) })}` : ''}
                </Alert>
              ) : (
                <Chip size="small" color="success" label={t('paidTag')} sx={{ mt: 1 }} />
              )}
            </CardContent>
            {o.status !== 'Completed' && (
              <CardActions sx={{ flexWrap: 'wrap', gap: 1, px: 2, pb: 2 }}>
                {o.address && (
                  <Button startIcon={<MapIcon />} href={mapsUrl(o.address)} target="_blank" rel="noopener">
                    {t('openMap')}
                  </Button>
                )}
                <Button startIcon={<PhoneIcon />} href={`tel:${o.customerPhone}`}>
                  {t('callCustomer')}
                </Button>
                {o.status === 'Ready' && (
                  <Button variant="contained" onClick={() => run(() => dispatchMyDelivery(o.id))}>
                    {t('left')}
                  </Button>
                )}
                {o.status === 'OutForDelivery' && (
                  <Button variant="contained" color="success" onClick={() => run(() => completeMyDelivery(o.id))}>
                    {t('delivered')}
                  </Button>
                )}
              </CardActions>
            )}
          </Card>
        );
      })}
    </Stack>
  );
}
