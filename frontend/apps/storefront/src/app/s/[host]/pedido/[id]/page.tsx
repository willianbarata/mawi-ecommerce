import type { Metadata } from 'next';
import { notFound } from 'next/navigation';
import { OrderView } from '@/components/checkout/OrderView';

type Params = Promise<{ host: string; id: string }>;

export const metadata: Metadata = { robots: { index: false } };

/** Obrigado / acompanhamento do pedido (F4-FE-05). */
export default async function OrderPage({ params }: { params: Params }) {
  const { id } = await params;
  if (!/^[0-9a-f-]{36}$/i.test(id)) notFound();
  return <OrderView sessionId={id} />;
}
