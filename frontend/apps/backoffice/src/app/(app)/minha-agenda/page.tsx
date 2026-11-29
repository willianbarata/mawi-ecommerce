'use client';

import { okData, useGetMeContext } from '@orbe/api-client';
import { ForbiddenState, LoadingSkeleton, PageContainer, PageHeader } from '@orbe/ui';
import { useTranslations } from 'next-intl';
import { MyAgenda } from '@/features/scheduling/MyAgenda';
import { can } from '@/lib/permissions';

/** App do profissional (F9-FE-07). */
export default function MyAgendaPage() {
  const t = useTranslations('agenda');
  const context = okData(useGetMeContext().data);
  return (
    <PageContainer>
      <PageHeader title={t('myAgendaTitle')} subtitle={t('myAgendaSubtitle')} />
      {!context ? <LoadingSkeleton /> : !can(context.permissions, 'scheduling.own.read') ? <ForbiddenState /> : <MyAgenda canRecords={can(context.permissions, 'scheduling.own.records')} />}
    </PageContainer>
  );
}
