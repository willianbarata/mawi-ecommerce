import type { Metadata } from 'next';
import { notFound } from 'next/navigation';
import { ProductView } from '@/components/ProductView';
import { getCategories, getProduct, getStore } from '@/lib/api';
import { absoluteUrl } from '@/lib/host';

type Params = Promise<{ host: string; slug: string }>;

async function load(params: Params) {
  const { host, slug } = await params;
  const store = decodeURIComponent(host);
  return { host: store, product: await getProduct(store, decodeURIComponent(slug)) };
}

export async function generateMetadata({ params }: { params: Params }): Promise<Metadata> {
  const { host, product } = await load(params);
  if (!product) return {};
  const image = absoluteUrl(host, product.gallery[0]?.large ?? product.gallery[0]?.medium);
  return {
    title: product.name,
    description: product.shortDescription ?? product.description?.slice(0, 160) ?? undefined,
    openGraph: { title: product.name, images: image ? [image] : undefined },
  };
}

/** Página do produto (F4-FE-03) com dados estruturados (JSON-LD) para o Google. */
export default async function ProductPage({ params }: { params: Params }) {
  const { host, product } = await load(params);
  if (!product) notFound();
  const [store, categories] = await Promise.all([getStore(host), getCategories(host)]);

  const jsonLd = {
    '@context': 'https://schema.org',
    '@type': 'Product',
    name: product.name,
    description: product.shortDescription ?? product.description ?? undefined,
    image: product.gallery.map((g) => absoluteUrl(host, g.large ?? g.medium)).filter(Boolean),
    sku: product.id,
    offers: {
      '@type': 'Offer',
      priceCurrency: store?.currency ?? 'BRL',
      price: product.price.toFixed(2),
      availability: product.available ? 'https://schema.org/InStock' : 'https://schema.org/OutOfStock',
    },
  };

  return (
    <>
      <script type="application/ld+json" dangerouslySetInnerHTML={{ __html: JSON.stringify(jsonLd).replace(/</g, '\\u003c') }} />
      <ProductView product={product} category={categories.find((c) => c.id === product.categoryId)} whatsAppNumber={store?.whatsAppNumber} />
    </>
  );
}
