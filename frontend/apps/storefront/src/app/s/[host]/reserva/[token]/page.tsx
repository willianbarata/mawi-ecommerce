import type { Metadata } from 'next';
import { ReservationView } from '@/components/booking/BookingView';
import { t } from '@/lib/i18n';

type Params = Promise<{ host: string; token: string }>;

export const metadata: Metadata = { title: t('booking.yourBooking'), robots: { index: false } };

/** Minha reserva pelo link secreto (ver, confirmar, cancelar). */
export default async function ReservationPage({ params }: { params: Params }) {
  const { token } = await params;
  return <ReservationView token={token} />;
}
