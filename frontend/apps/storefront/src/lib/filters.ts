/** Filtros da categoria/busca na URL (F4-FE-02): links indexáveis e compartilháveis. */

export const SORTS = ['relevance', 'price_asc', 'price_desc', 'name', 'discount'] as const;
export type Sort = (typeof SORTS)[number];

export interface ListingFilters {
  minPrice?: number;
  maxPrice?: number;
  inStock: boolean;
  /** Opções de variação no formato "Cor:Azul". */
  attr: string[];
  sort: Sort;
}

type Raw = Record<string, string | string[] | undefined>;

const first = (v: string | string[] | undefined) => (Array.isArray(v) ? v[0] : v);
const list = (v: string | string[] | undefined) => (v === undefined ? [] : Array.isArray(v) ? v : [v]);

function price(v: string | string[] | undefined): number | undefined {
  const n = Number(String(first(v) ?? '').replace(',', '.'));
  return Number.isFinite(n) && n > 0 ? n : undefined;
}

export function parseFilters(raw: Raw): ListingFilters {
  const sort = first(raw.sort);
  return {
    minPrice: price(raw.minPrice),
    maxPrice: price(raw.maxPrice),
    inStock: first(raw.inStock) === '1',
    attr: [...new Set(list(raw.attr).filter((a) => /^[^:]+:.+$/.test(a)))].slice(0, 20),
    sort: (SORTS as readonly string[]).includes(sort ?? '') ? (sort as Sort) : 'relevance',
  };
}

/** Parâmetros da API (sem os vazios). */
export function toApiParams(f: ListingFilters) {
  return {
    ...(f.minPrice ? { minPrice: f.minPrice } : {}),
    ...(f.maxPrice ? { maxPrice: f.maxPrice } : {}),
    ...(f.inStock ? { inStock: true } : {}),
    ...(f.attr.length ? { attr: f.attr } : {}),
    ...(f.sort !== 'relevance' ? { sort: f.sort } : {}),
  };
}

/** Query string da página (base + filtros), voltando sempre para a página 1. */
export function toSearch(base: Record<string, string>, f: ListingFilters): string {
  const sp = new URLSearchParams(base);
  if (f.minPrice) sp.set('minPrice', String(f.minPrice));
  if (f.maxPrice) sp.set('maxPrice', String(f.maxPrice));
  if (f.inStock) sp.set('inStock', '1');
  for (const a of f.attr) sp.append('attr', a);
  if (f.sort !== 'relevance') sp.set('sort', f.sort);
  return sp.toString();
}

export function toggleAttr(f: ListingFilters, key: string, value: string): ListingFilters {
  const token = `${key}:${value}`;
  return { ...f, attr: f.attr.includes(token) ? f.attr.filter((a) => a !== token) : [...f.attr, token] };
}

/** Quantos filtros estão ligados (para o selo do botão "Filtrar"). */
export function activeCount(f: ListingFilters): number {
  return (f.minPrice ? 1 : 0) + (f.maxPrice ? 1 : 0) + (f.inStock ? 1 : 0) + f.attr.length;
}
