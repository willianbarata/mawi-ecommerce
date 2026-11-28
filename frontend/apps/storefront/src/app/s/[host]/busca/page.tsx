import type { Metadata } from 'next';
import { Listing } from '@/components/Listing';
import { getProducts } from '@/lib/api';
import { t } from '@/lib/i18n';

type Params = Promise<{ host: string }>;
type Search = Promise<{ q?: string; page?: string }>;

const PAGE_SIZE = 24;

export async function generateMetadata({ searchParams }: { searchParams: Search }): Promise<Metadata> {
  const q = (await searchParams).q?.trim();
  return { title: q ? t('store.searchResults', { q }) : t('store.allProducts'), robots: { index: false } };
}

/** Busca e "ver tudo" (F4-FE-02). */
export default async function SearchPage({ params, searchParams }: { params: Params; searchParams: Search }) {
  const host = decodeURIComponent((await params).host);
  const sp = await searchParams;
  const q = sp.q?.trim().slice(0, 100) || undefined;
  const page = Math.max(1, Number(sp.page) || 1);
  const result = await getProducts(host, { q, page, pageSize: PAGE_SIZE });
  return (
    <Listing
      title={q ? t('store.searchResults', { q }) : t('store.allProducts')}
      products={result.items}
      page={page}
      pageSize={PAGE_SIZE}
      total={Number(result.totalCount)}
      basePath="/busca"
      query={q ? { q } : {}}
    />
  );
}
