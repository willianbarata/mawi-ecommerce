import type { Metadata } from 'next';
import { Listing } from '@/components/Listing';
import { getFacets, getProducts } from '@/lib/api';
import { parseFilters, toApiParams } from '@/lib/filters';
import { t } from '@/lib/i18n';

type Params = Promise<{ host: string }>;
type Search = Promise<Record<string, string | string[] | undefined>>;

const PAGE_SIZE = 24;

export async function generateMetadata({ searchParams }: { searchParams: Search }): Promise<Metadata> {
  const raw = (await searchParams).q;
  const q = (Array.isArray(raw) ? raw[0] : raw)?.trim();
  return { title: q ? t('store.searchResults', { q }) : t('store.allProducts'), robots: { index: false } };
}

/** Busca e "ver tudo" (F4-FE-02). */
export default async function SearchPage({ params, searchParams }: { params: Params; searchParams: Search }) {
  const host = decodeURIComponent((await params).host);
  const sp = await searchParams;
  const rawQ = Array.isArray(sp.q) ? sp.q[0] : sp.q;
  const q = rawQ?.trim().slice(0, 100) || undefined;
  const page = Math.max(1, Number(sp.page) || 1);
  const filters = parseFilters(sp);
  const [result, facets] = await Promise.all([getProducts(host, { q, page, pageSize: PAGE_SIZE, ...toApiParams(filters) }), getFacets(host, { q })]);
  return (
    <Listing
      title={q ? t('store.searchResults', { q }) : t('store.allProducts')}
      products={result.items}
      page={page}
      pageSize={PAGE_SIZE}
      total={Number(result.totalCount)}
      basePath="/busca"
      query={q ? { q } : {}}
      filters={filters}
      facets={facets}
    />
  );
}
