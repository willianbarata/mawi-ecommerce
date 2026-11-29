import type { Metadata } from 'next';
import { BookingView } from '@/components/booking/BookingView';
import { t } from '@/lib/i18n';

export const metadata: Metadata = { title: t('booking.title') };

/** Agendamento online (F9-FE-04): empresa pelo domínio da loja. */
export default function BookingPage() {
  return <BookingView />;
}
