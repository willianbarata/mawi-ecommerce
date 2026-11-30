import type { Metadata } from 'next';
import { ServiceRequestView } from '@/components/serviceorders/ServiceOrderViews';
import { t } from '@/lib/i18n';

export const metadata: Metadata = { title: t('osPublic.requestTitle') };

/** Abertura de chamado pelo site da loja (F10-BE-12). */
export default function ServiceRequestPage() {
  return <ServiceRequestView />;
}
