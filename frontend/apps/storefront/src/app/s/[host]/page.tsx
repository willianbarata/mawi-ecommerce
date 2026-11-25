import { StorePlaceholder } from './StorePlaceholder';

/** Vitrine do tenant (SSR/ISR). Os blocos e o catálogo chegam na F4 (docs/30). */
export default async function StoreHome({ params }: { params: Promise<{ host: string }> }) {
  const { host } = await params;
  return <StorePlaceholder host={decodeURIComponent(host)} />;
}
