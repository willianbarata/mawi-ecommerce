'use client';

import Tab from '@mui/material/Tab';
import Tabs from '@mui/material/Tabs';
import { okData, useGetMeContext } from '@orbe/api-client';
import { ForbiddenState, LoadingSkeleton, PageContainer, PageHeader } from '@orbe/ui';
import { useTranslations } from 'next-intl';
import { useRouter, useSearchParams } from 'next/navigation';
import { Suspense } from 'react';
import { DiningSettingsPanel, StationsPanel, TableMap, TablesSetup } from '@/features/dining/DiningScreens';
import { TabScreen } from '@/features/dining/TabScreen';
import { can } from '@/lib/permissions';

/** Salão (F8-FE-01/02/04): mapa de mesas, conta da mesa (app do garçom), mesas/áreas com QR, praças e taxas. */
function Salao() {
  const t = useTranslations('dining');
  const router = useRouter();
  const params = useSearchParams();
  const context = okData(useGetMeContext().data);
  if (!context) return <LoadingSkeleton />;
  const p = context.permissions;
  if (!can(p, 'foodservice.tables.read')) return <ForbiddenState />;

  const tabId = params.get('conta');
  if (tabId) return <TabScreen tabId={tabId} onBack={() => router.replace('/salao')} />;

  const tabs = [
    { key: 'mesas', label: t('tabMap'), show: true },
    { key: 'cadastro', label: t('tabSetup'), show: can(p, 'foodservice.tables.manage') },
    { key: 'pracas', label: t('tabStations'), show: can(p, 'foodservice.stations.manage') },
    { key: 'taxas', label: t('tabSettings'), show: can(p, 'foodservice.settings.manage') },
  ].filter((x) => x.show);
  const current = tabs.find((x) => x.key === params.get('aba'))?.key ?? 'mesas';

  return (
    <>
      <PageHeader title={t('title')} subtitle={t('subtitle')} />
      {tabs.length > 1 && (
        <Tabs value={current} onChange={(_, v: string) => router.replace(`/salao?aba=${v}`)} variant="scrollable" allowScrollButtonsMobile sx={{ mb: 2 }}>
          {tabs.map((x) => (
            <Tab key={x.key} value={x.key} label={x.label} />
          ))}
        </Tabs>
      )}
      {current === 'mesas' && <TableMap onOpenTab={(id) => router.push(`/salao?conta=${id}`)} />}
      {current === 'cadastro' && <TablesSetup />}
      {current === 'pracas' && <StationsPanel />}
      {current === 'taxas' && <DiningSettingsPanel />}
    </>
  );
}

export default function SalaoPage() {
  return (
    <PageContainer>
      <Suspense>
        <Salao />
      </Suspense>
    </PageContainer>
  );
}
