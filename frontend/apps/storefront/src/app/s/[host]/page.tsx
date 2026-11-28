import type { StorefrontBlockDto } from '@orbe/api-client';
import { Blocks } from '@/components/Blocks';
import { getCategories, getProducts, getStore, getStorePage } from '@/lib/api';
import { parseSettings } from '@/lib/theme';

type Params = Promise<{ host: string }>;

/** Sem página "home" publicada, a loja mostra banners, categorias e produtos (vitrine mínima). */
const DEFAULT_BLOCKS: StorefrontBlockDto[] = [
  { id: 'banners', type: 'BannerCarousel', title: null, subtitle: null, settingsJson: '{}', sortOrder: 0, isVisible: true },
  { id: 'categories', type: 'CategoryShowcase', title: null, subtitle: null, settingsJson: '{}', sortOrder: 1, isVisible: true },
  { id: 'products', type: 'ProductGrid', title: null, subtitle: null, settingsJson: '{"limit":12}', sortOrder: 2, isVisible: true },
  { id: 'whatsapp', type: 'WhatsAppCta', title: null, subtitle: null, settingsJson: '{}', sortOrder: 3, isVisible: true },
];

export default async function StoreHome({ params }: { params: Params }) {
  const host = decodeURIComponent((await params).host);
  const [store, page, categories] = await Promise.all([getStore(host), getStorePage(host, 'home'), getCategories(host)]);
  const blocks = page?.blocks.length ? page.blocks : DEFAULT_BLOCKS;

  // Produtos de cada bloco de vitrine (limite e categoria vêm das configurações do bloco).
  const productBlocks = blocks.filter((b) => b.isVisible && (b.type === 'FeaturedProducts' || b.type === 'ProductGrid'));
  const products = Object.fromEntries(
    await Promise.all(
      productBlocks.map(async (b) => {
        const s = parseSettings(b.settingsJson);
        const limit = typeof s.limit === 'number' ? Math.min(s.limit, 24) : 8;
        const categoryId = typeof s.categoryId === 'string' ? s.categoryId : undefined;
        const result = await getProducts(host, { pageSize: limit, categoryId });
        return [b.id, result.items] as const;
      }),
    ),
  );

  return <Blocks blocks={blocks} data={{ banners: store?.banners ?? [], categories, products, whatsAppNumber: store?.whatsAppNumber }} />;
}
