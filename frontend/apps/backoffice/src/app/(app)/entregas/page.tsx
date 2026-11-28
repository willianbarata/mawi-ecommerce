'use client';

import { PageContainer } from '@orbe/ui';
import { CourierDeliveries } from '@/features/foodservice/CourierDeliveries';

/** App do entregador (PWA do painel no celular). */
export default function EntregasPage() {
  return (
    <PageContainer maxWidth="sm">
      <CourierDeliveries />
    </PageContainer>
  );
}
