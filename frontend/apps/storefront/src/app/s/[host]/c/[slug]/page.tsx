import type { Metadata } from 'next';
import { notFound } from 'next/navigation';
import { Listing } from '@/components/Listing';
import { getCategories, getProducts } from '@/lib/api';

type Params = Promise<{ host: string; slug: string }>;
type Search = Promise<{ page?: string }>;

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
  const page = Math.max(1, Number((await searchParams).page) || 1);
  const result = await getProducts(store, { categoryId: category.id, page, pageSize: PAGE_SIZE });
  return <Listing title={category.name} products={result.items} page={page} pageSize={PAGE_SIZE} total={Number(result.totalCount)} basePath={`/c/${category.slug}`} />;
}
