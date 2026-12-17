'use client';

import { okData, useGetMeContext } from '@mawi/api-client';
import { ForbiddenState, LoadingSkeleton } from '@mawi/ui';
import { KitchenDisplay } from '@/features/dining/KitchenDisplay';
import { can } from '@/lib/permissions';

/** KDS da cozinha (F8-FE-03): tela cheia, pensada para TV/tablet na praça. */
export default function CozinhaPage() {
  const context = okData(useGetMeContext().data);
  if (!context) return <LoadingSkeleton />;
  if (!can(context.permissions, 'foodservice.kds.read')) return <ForbiddenState />;
  return <KitchenDisplay />;
}
