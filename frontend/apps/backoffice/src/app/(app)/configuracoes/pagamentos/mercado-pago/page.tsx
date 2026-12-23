'use client';

import Alert from '@mui/material/Alert';
import Button from '@mui/material/Button';
import CircularProgress from '@mui/material/CircularProgress';
import Stack from '@mui/material/Stack';
import Typography from '@mui/material/Typography';
import { ApiError, connectPaymentAccount } from '@mawi/api-client';
import { PageContainer } from '@mawi/ui';
import { useQueryClient } from '@tanstack/react-query';
import NextLink from 'next/link';
import { useRouter } from 'next/navigation';
import { useTranslations } from 'next-intl';
import { useEffect, useRef, useState } from 'react';

const BACK = '/configuracoes/pagamentos';

/** Volta do Mercado Pago (RN-PAY-05): entrega a autorização à API, que confere se foi este usuário que a pediu. */
export default function MercadoPagoReturnPage() {
  const t = useTranslations('paymentAccount');
  const router = useRouter();
  const queryClient = useQueryClient();
  const started = useRef(false);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    // A autorização vale uma vez só: nunca envia duas vezes.
    if (started.current) return;
    started.current = true;
    const params = new URLSearchParams(window.location.search);
    const code = params.get('code');
    const state = params.get('state');
    window.history.replaceState(null, '', window.location.pathname);
    if (!code || !state) {
      setError(t('denied'));
      return;
    }
    connectPaymentAccount({ code, state })
      .then(async () => {
        await queryClient.invalidateQueries();
        router.replace(BACK);
      })
      .catch((e) => setError(e instanceof ApiError ? e.message : t('error')));
  }, [queryClient, router, t]);

  return (
    <PageContainer maxWidth="sm">
      <Stack spacing={2} alignItems="center" sx={{ py: 8, textAlign: 'center' }}>
        {error ? (
          <>
            <Typography variant="h6" component="h1">{t('connectFailed')}</Typography>
            <Alert severity="error">{error}</Alert>
            <Button component={NextLink} href={BACK} variant="contained">{t('back')}</Button>
          </>
        ) : (
          <>
            <CircularProgress />
            <Typography component="h1">{t('connecting')}</Typography>
          </>
        )}
      </Stack>
    </PageContainer>
  );
}
