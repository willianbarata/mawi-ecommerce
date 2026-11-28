'use client';

import { okData, useGetMeContext } from '@orbe/api-client';
import { ForbiddenState, LoadingSkeleton, PageContainer } from '@orbe/ui';
import { OrderBoard } from '@/features/foodservice/OrderBoard';
import { can } from '@/lib/permissions';

/** Painel de pedidos do cardápio digital (F5-FE-04). */
export default function PedidosPage() {
  const context = okData(useGetMeContext().data);
  if (!context) return <PageContainer><LoadingSkeleton /></PageContainer>;
  if (!can(context.permissions, 'foodservice.orders.read')) return <PageContainer><ForbiddenState /></PageContainer>;
  return (
    <PageContainer maxWidth="xl">
      <OrderBoard permissions={context.permissions} />
    </PageContainer>
  );
}
