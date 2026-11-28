import type { Metadata } from 'next';
import { notFound } from 'next/navigation';
import { PolicyView } from '@/components/PolicyView';
import { getPolicy } from '@/lib/api';

type Params = Promise<{ host: string; type: string }>;

async function load(params: Params) {
  const { host, type } = await params;
  return getPolicy(decodeURIComponent(host), type);
}

export async function generateMetadata({ params }: { params: Params }): Promise<Metadata> {
  return { title: (await load(params))?.title };
}

/** Políticas da loja (privacidade/LGPD, trocas/CDC art. 49, entrega, pagamentos) — F4-FE-06. */
export default async function PolicyPage({ params }: { params: Params }) {
  const policy = await load(params);
  if (!policy) notFound();
  return <PolicyView title={policy.title} content={policy.content} lastUpdated={policy.lastUpdated} />;
}
