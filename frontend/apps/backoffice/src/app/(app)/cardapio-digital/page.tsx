'use client';

import Tab from '@mui/material/Tab';
import Tabs from '@mui/material/Tabs';
import { okData, useGetMeContext } from '@orbe/api-client';
import { ForbiddenState, LoadingSkeleton, PageContainer, PageHeader } from '@orbe/ui';
import { useTranslations } from 'next-intl';
import { useRouter, useSearchParams } from 'next/navigation';
import { Suspense } from 'react';
import { AreasPanel, CouriersPanel, PeriodsPanel, QrPanel, SettingsPanel } from '@/features/foodservice/FoodAdmin';
import { can } from '@/lib/permissions';

const TABS = [
  { key: 'configuracoes', label: 'settings', permission: 'foodservice.settings.manage' },
  { key: 'horarios', label: 'periods', permission: 'foodservice.menu.manage' },
  { key: 'entrega', label: 'deliveryAreas', permission: 'foodservice.delivery.manage' },
  { key: 'entregadores', label: 'couriers', permission: 'foodservice.delivery.manage' },
  { key: 'qrcode', label: 'qrCodes', permission: 'foodservice.menu.manage' },
] as const;

/** Cardápio digital e delivery no painel (F5-FE-05 e F5-FE-07): uma aba por assunto, conforme a permissão. */
function CardapioDigital() {
  const t = useTranslations('food');
  const router = useRouter();
  const params = useSearchParams();
  const context = okData(useGetMeContext().data);
  if (!context) return <LoadingSkeleton />;
  const tabs = TABS.filter((tab) => can(context.permissions, tab.permission));
  if (tabs.length === 0) return <ForbiddenState />;
  const current = tabs.find((tab) => tab.key === params.get('aba'))?.key ?? tabs[0]!.key;
  return (
    <>
      <PageHeader title={t('hubTitle')} subtitle={t('hubHint')} />
      <Tabs value={current} onChange={(_, v: string) => router.replace(`/cardapio-digital?aba=${v}`)} variant="scrollable" allowScrollButtonsMobile sx={{ mb: 2 }}>
        {tabs.map((tab) => (
          <Tab key={tab.key} value={tab.key} label={t(tab.label)} />
        ))}
      </Tabs>
      {current === 'configuracoes' && <SettingsPanel />}
      {current === 'horarios' && <PeriodsPanel />}
      {current === 'entrega' && <AreasPanel />}
      {current === 'entregadores' && <CouriersPanel />}
      {current === 'qrcode' && <QrPanel />}
    </>
  );
}

export default function CardapioDigitalPage() {
  return (
    <PageContainer>
      <Suspense>
        <CardapioDigital />
      </Suspense>
    </PageContainer>
  );
}
