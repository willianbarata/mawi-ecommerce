'use client';

import { okData, useGetMeContext } from '@mawi/api-client';
import { ForbiddenState, LoadingSkeleton, PageContainer } from '@mawi/ui';
import { useParams } from 'next/navigation';
import { ServiceOrderDetail } from '@/features/serviceorders/ServiceOrderDetail';
import { can } from '@/lib/permissions';

export default function ServiceOrderPage() {
  const { id } = useParams<{ id: string }>();
  const context = okData(useGetMeContext().data);
  return (
    <PageContainer maxWidth="lg">
      {!context ? <LoadingSkeleton /> : can(context.permissions, 'serviceorders.orders.read') ? <ServiceOrderDetail id={id} /> : <ForbiddenState />}
    </PageContainer>
  );
}
