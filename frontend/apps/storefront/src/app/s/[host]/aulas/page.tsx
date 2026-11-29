import type { Metadata } from 'next';
import { ClassesView } from '@/components/booking/ClassesView';
import { t } from '@/lib/i18n';

export const metadata: Metadata = { title: t('booking.classesTitle') };

/** Aulas coletivas (F9-BE-11): empresa pelo domínio da loja. */
export default function ClassesPage() {
  return <ClassesView />;
}
