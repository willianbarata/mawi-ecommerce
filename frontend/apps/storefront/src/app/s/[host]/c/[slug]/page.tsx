import type { Metadata } from 'next';
import { notFound } from 'next/navigation';
import { Listing } from '@/components/Listing';
import { getCategories, getFacets, getProducts } from '@/lib/api';
import { parseFilters, toApiParams } from '@/lib/filters';

type Params = Promise<{ host: string; slug: string }>;
type Search = Promise<Record<string, string | string[] | undefined>>;

const PAGE_SIZE = 24;

async function findCategory(params: Params) {
  const { host, slug } = await params;
  const store = decodeURIComponent(host);
  const category = (await getCategories(store)).find((c) => c.slug === slug);
  return { store, category };
}

export async function generateMetadata({ params }: { params: Params }): Promise<Metadata> {
  const { category } = await findCategory(params);
  return { title: category?.name };
}

/** Página da categoria (F4-FE-02). */
export default async function CategoryPage({ params, searchParams }: { params: Params; searchParams: Search }) {
  const { store, category } = await findCategory(params);
  if (!category) notFound();
  const sp = await searchParams;
  const page = Math.max(1, Number(sp.page) || 1);
  const filters = parseFilters(sp);
  const [result, facets] = await Promise.all([
    getProducts(store, { categoryId: category.id, page, pageSize: PAGE_SIZE, ...toApiParams(filters) }),
    getFacets(store, { categoryId: category.id }),
  ]);
  return (
    <Listing title={category.name} products={result.items} page={page} pageSize={PAGE_SIZE} total={Number(result.totalCount)} basePath={`/c/${category.slug}`} filters={filters} facets={facets} />
  );
}
