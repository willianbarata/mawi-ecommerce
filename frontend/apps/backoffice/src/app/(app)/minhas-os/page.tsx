'use client';

import { okData, useGetMeContext } from '@orbe/api-client';
import { ForbiddenState, LoadingSkeleton, PageContainer, PageHeader } from '@orbe/ui';
import { useTranslations } from 'next-intl';
import { TechnicianApp } from '@/features/serviceorders/TechnicianApp';
import { can } from '@/lib/permissions';

/** App do técnico (F10-FE-06): mobile-first, funciona sem internet. */
export default function MyServiceOrdersPage() {
  const t = useTranslations('serviceOrders');
  const context = okData(useGetMeContext().data);
  return (
    <PageContainer maxWidth="md">
      <PageHeader title={t('myTitle')} subtitle={t('mySubtitle')} />
      {!context ? <LoadingSkeleton /> : can(context.permissions, 'serviceorders.own.read') ? <TechnicianApp /> : <ForbiddenState />}
    </PageContainer>
  );
}
