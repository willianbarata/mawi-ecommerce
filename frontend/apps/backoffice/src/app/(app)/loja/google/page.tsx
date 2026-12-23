'use client';

import Alert from '@mui/material/Alert';
import Button from '@mui/material/Button';
import Card from '@mui/material/Card';
import CardContent from '@mui/material/CardContent';
import MenuItem from '@mui/material/MenuItem';
import Stack from '@mui/material/Stack';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import ContentCopyIcon from '@mui/icons-material/ContentCopy';
import OpenInNewIcon from '@mui/icons-material/OpenInNew';
import { ErrorState, LoadingSkeleton, PageContainer, PageHeader } from '@mawi/ui';
import { useTranslations } from 'next-intl';
import NextLink from 'next/link';
import { useRouter } from 'next/navigation';
import { useState } from 'react';
import { FEED_AGES, FEED_GENDERS, googleFeedUrl, storeUrl, useStore } from '@/features/storefront/store';

const STEPS = ['account', 'site', 'shipping', 'feed', 'wait'] as const;
const TIPS = ['photo', 'color', 'barcode'] as const;
const MERCHANT_CENTER = 'https://merchants.google.com/';

/** Google Shopping (F4-FE-12): link da lista de produtos e passo a passo do cadastro no Merchant Center. */
export default function LojaGooglePage() {
  const t = useTranslations('storeAdmin.google');
  const router = useRouter();
  const { store, loading } = useStore();
  const [age, setAge] = useState('');
  const [gender, setGender] = useState('');
  const [copy, setCopy] = useState<'copied' | 'copyError' | null>(null);

  if (loading) return <PageContainer><LoadingSkeleton /></PageContainer>;
  if (!store) return <PageContainer><ErrorState onRetry={() => router.push('/loja')} /></PageContainer>;

  const feed = googleFeedUrl(store, age, gender);
  const copyLink = async () => {
    try {
      await navigator.clipboard.writeText(feed);
      setCopy('copied');
    } catch {
      setCopy('copyError');
    }
  };

  return (
    <PageContainer>
      <PageHeader title={t('title')} onBack={() => router.push('/loja')} />
      <Stack spacing={2}>
        <Typography color="text.secondary">{t('intro')}</Typography>
        {store.status !== 'Published' && <Alert severity="warning">{t('notPublished')}</Alert>}

        <Card>
          <CardContent>
            <Stack spacing={2}>
              <Typography variant="h6" component="h2">{t('linkTitle')}</Typography>
              <Typography variant="body2" color="text.secondary">{t('audienceHint')}</Typography>
              <Stack direction={{ xs: 'column', sm: 'row' }} spacing={2}>
                <TextField select fullWidth label={t('age')} value={age || 'none'} onChange={(e) => { setAge(e.target.value === 'none' ? '' : e.target.value); setCopy(null); }}>
                  {(['none', ...FEED_AGES] as const).map((a) => <MenuItem key={a} value={a}>{t(`ages.${a}`)}</MenuItem>)}
                </TextField>
                <TextField select fullWidth label={t('gender')} value={gender || 'none'} onChange={(e) => { setGender(e.target.value === 'none' ? '' : e.target.value); setCopy(null); }}>
                  {(['none', ...FEED_GENDERS] as const).map((g) => <MenuItem key={g} value={g}>{t(`genders.${g}`)}</MenuItem>)}
                </TextField>
              </Stack>
              <TextField label={t('linkTitle')} value={feed} helperText={t('linkHint')} fullWidth multiline slotProps={{ input: { readOnly: true } }} />
              <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1}>
                <Button variant="contained" startIcon={<ContentCopyIcon />} onClick={() => void copyLink()}>{t('copy')}</Button>
                <Button endIcon={<OpenInNewIcon />} href={feed} target="_blank" rel="noopener">{t('view')}</Button>
              </Stack>
              {copy && <Alert severity={copy === 'copied' ? 'success' : 'error'}>{t(copy)}</Alert>}
            </Stack>
          </CardContent>
        </Card>

        <Card>
          <CardContent>
            <Typography variant="h6" component="h2">{t('stepsTitle')}</Typography>
            <Stack component="ol" spacing={2} sx={{ pl: 3, my: 2 }}>
              {STEPS.map((s) => (
                <li key={s}>
                  <Typography variant="subtitle1">{t(`steps.${s}.title`)}</Typography>
                  <Typography variant="body2" color="text.secondary">{t(`steps.${s}.text`, { url: storeUrl(store) })}</Typography>
                  {s === 'account' && <Button size="small" endIcon={<OpenInNewIcon />} href={MERCHANT_CENTER} target="_blank" rel="noopener">{t('openMerchant')}</Button>}
                  {s === 'shipping' && <Button size="small" component={NextLink} href="/loja/frete">{t('openShipping')}</Button>}
                </li>
              ))}
            </Stack>
            <Typography variant="caption" color="text.secondary">{t('menusMayVary')}</Typography>
          </CardContent>
        </Card>

        <Card>
          <CardContent>
            <Typography variant="h6" component="h2">{t('tipsTitle')}</Typography>
            <Stack component="ul" spacing={1} sx={{ pl: 3, mb: 0 }}>
              {TIPS.map((k) => <Typography key={k} component="li" variant="body2">{t(`tips.${k}`)}</Typography>)}
            </Stack>
          </CardContent>
        </Card>
      </Stack>
    </PageContainer>
  );
}
