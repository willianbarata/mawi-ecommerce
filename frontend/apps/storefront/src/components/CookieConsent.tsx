'use client';

import Button from '@mui/material/Button';
import Link from '@mui/material/Link';
import Paper from '@mui/material/Paper';
import Stack from '@mui/material/Stack';
import Typography from '@mui/material/Typography';
import NextLink from 'next/link';
import Script from 'next/script';
import { useEffect, useState } from 'react';
import { t } from '@/lib/i18n';

type Consent = 'all' | 'essential';
const KEY = 'mawi.consent';

interface Pixels {
  googleAnalyticsId?: string | null;
  metaPixelId?: string | null;
}

/**
 * Banner de cookies (LGPD, F4-FE-06): nada de medição/anúncio antes da escolha.
 * Os pixels (F4-FE-07) só carregam com "Aceitar todos"; IDs inválidos são ignorados.
 */
export function CookieConsent({ googleAnalyticsId, metaPixelId }: Pixels) {
  const [consent, setConsent] = useState<Consent | null | undefined>(undefined);

  useEffect(() => {
    const saved = window.localStorage.getItem(KEY);
    setConsent(saved === 'all' || saved === 'essential' ? saved : null);
  }, []);

  const choose = (value: Consent) => {
    window.localStorage.setItem(KEY, value);
    setConsent(value);
  };

  const ga = googleAnalyticsId && /^G-[A-Z0-9]{4,20}$/.test(googleAnalyticsId) ? googleAnalyticsId : null;
  const meta = metaPixelId && /^\d{5,20}$/.test(metaPixelId) ? metaPixelId : null;

  return (
    <>
      {consent === 'all' && ga && (
        <>
          <Script src={`https://www.googletagmanager.com/gtag/js?id=${ga}`} strategy="afterInteractive" />
          <Script id="ga4" strategy="afterInteractive">
            {`window.dataLayer=window.dataLayer||[];function gtag(){dataLayer.push(arguments);}gtag('js',new Date());gtag('config','${ga}');`}
          </Script>
        </>
      )}
      {consent === 'all' && meta && (
        <Script id="meta-pixel" strategy="afterInteractive">
          {`!function(f,b,e,v,n,t,s){if(f.fbq)return;n=f.fbq=function(){n.callMethod?n.callMethod.apply(n,arguments):n.queue.push(arguments)};if(!f._fbq)f._fbq=n;n.push=n;n.loaded=!0;n.version='2.0';n.queue=[];t=b.createElement(e);t.async=!0;t.src=v;s=b.getElementsByTagName(e)[0];s.parentNode.insertBefore(t,s)}(window,document,'script','https://connect.facebook.net/en_US/fbevents.js');fbq('init','${meta}');fbq('track','PageView');`}
        </Script>
      )}

      {consent === null && (
        <Paper
          elevation={8}
          role="dialog"
          aria-live="polite"
          sx={{ position: 'fixed', left: 16, right: 16, bottom: 'calc(16px + env(safe-area-inset-bottom))', zIndex: (theme) => theme.zIndex.snackbar, p: 2, maxWidth: 720, mx: 'auto' }}
        >
          <Stack direction={{ xs: 'column', sm: 'row' }} spacing={2} alignItems={{ sm: 'center' }}>
            <Typography variant="body2" sx={{ flex: 1 }}>
              {t('cookies.message')}{' '}
              <Link component={NextLink} href="/politicas/Privacy">
                {t('cookies.policy')}
              </Link>
            </Typography>
            <Stack direction="row" spacing={1}>
              <Button variant="outlined" onClick={() => choose('essential')}>
                {t('cookies.reject')}
              </Button>
              <Button variant="contained" onClick={() => choose('all')}>
                {t('cookies.accept')}
              </Button>
            </Stack>
          </Stack>
        </Paper>
      )}
    </>
  );
}
