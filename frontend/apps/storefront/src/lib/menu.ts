import type { MenuOrderLineRequest, PublicMenuGroupDto, PublicMenuItemDto } from '@orbe/api-client';
import { estimateExtra, toChoices, type ModifierSelection } from './modifiers';

/**
 * Grupo de complementos ajustado ao tamanho escolhido (F5-FE-02): preço do sabor e nº máximo de sabores
 * do tamanho. Só para exibir — o servidor recalcula tudo no pedido.
 */
export function forVariant(group: PublicMenuGroupDto, variantId: string | null): PublicMenuGroupDto {
  if (!variantId) return group;
  const limit = group.variantLimits?.find((l) => l.variantId === variantId)?.max;
  return {
    ...group,
    max: limit ?? group.max,
    options: group.options.map((o) => ({ ...o, price: o.variantPrices?.find((p) => p.variantId === variantId)?.price ?? o.price })),
  };
}

/** Preço mostrado no card: o menor tamanho disponível, ou o preço do item. */
export function startingPrice(item: PublicMenuItemDto): { price: number; fromLabel: boolean } {
  const sizes = item.variants.filter((v) => v.available);
  const flavor = item.modifierGroups.find((g) => g.kind === 'PizzaFlavors' && g.min > 0);
  const flavorMin = (variantId: string | null) =>
    flavor ? Math.min(...forVariant(flavor, variantId).options.filter((o) => o.available).map((o) => o.price)) : 0;
  if (sizes.length > 0) {
    const prices = sizes.map((v) => v.price + (Number.isFinite(flavorMin(v.id)) ? flavorMin(v.id) : 0));
    return { price: Math.min(...prices), fromLabel: sizes.length > 1 || !!flavor };
  }

  const extra = flavorMin(null);
  return { price: item.price + (Number.isFinite(extra) ? extra : 0), fromLabel: !!flavor };
}

/** Linha da sacola: o que vai para o servidor + o que só serve para exibir. */
export interface BagLine {
  key: string;
  itemId: string;
  variantId: string | null;
  quantity: number;
  notes: string | null;
  selection: ModifierSelection;
  name: string;
  options: string | null;
  unitEstimate: number;
}

export function lineKey(itemId: string, variantId: string | null, selection: ModifierSelection, notes: string | null): string {
  const choices = toChoices(selection)
    .map((c) => `${c.groupId}:${c.optionId}:${c.quantity}`)
    .sort()
    .join('|');
  return [itemId, variantId ?? '-', choices, (notes ?? '').trim().toLowerCase()].join('#');
}

/** Estimativa do preço unitário (tamanho + complementos) só para a tela. */
export function estimateUnit(item: PublicMenuItemDto, variantId: string | null, selection: ModifierSelection): number {
  const base = variantId ? (item.variants.find((v) => v.id === variantId)?.price ?? item.price) : item.price;
  const groups = item.modifierGroups.map((g) => forVariant(g, variantId));
  return Math.round((base + estimateExtra(groups, selection)) * 100) / 100;
}

/** "Sabores: Calabresa, Camarão · Borda: Catupiry". */
export function describe(item: PublicMenuItemDto, variantId: string | null, selection: ModifierSelection): string | null {
  const parts = item.modifierGroups
    .map((g) => {
      const names = Object.entries(selection[g.id] ?? {})
        .filter(([, q]) => q > 0)
        .map(([optionId, q]) => {
          const name = g.options.find((o) => o.id === optionId)?.name ?? '';
          return q > 1 ? `${q}x ${name}` : name;
        });
      return names.length ? `${g.name}: ${names.join(', ')}` : null;
    })
    .filter((x): x is string => !!x);
  const size = variantId ? item.variants.find((v) => v.id === variantId)?.label : null;
  const all = size ? [size, ...parts] : parts;
  return all.length ? all.join(' · ') : null;
}

export function addLine(bag: BagLine[], line: BagLine): BagLine[] {
  const existing = bag.find((l) => l.key === line.key);
  if (existing) return bag.map((l) => (l.key === line.key ? { ...l, quantity: Math.min(99, l.quantity + line.quantity) } : l));
  return [...bag, line];
}

export function setQuantity(bag: BagLine[], key: string, quantity: number): BagLine[] {
  return quantity <= 0 ? bag.filter((l) => l.key !== key) : bag.map((l) => (l.key === key ? { ...l, quantity: Math.min(99, quantity) } : l));
}

export function bagCount(bag: BagLine[]): number {
  return bag.reduce((sum, l) => sum + l.quantity, 0);
}

export function bagEstimate(bag: BagLine[]): number {
  return Math.round(bag.reduce((sum, l) => sum + l.unitEstimate * l.quantity, 0) * 100) / 100;
}

/** O que o servidor recebe: só ids, quantidades e escolhas. */
export function toRequestLines(bag: BagLine[]): MenuOrderLineRequest[] {
  return bag.map((l) => ({ itemId: l.itemId, variantId: l.variantId, quantity: l.quantity, notes: l.notes, modifiers: toChoices(l.selection) }));
}

const storageKey = (host: string) => `orbe.menu.bag.${host}`;

export function loadBag(host: string): BagLine[] {
  try {
    const raw = window.localStorage.getItem(storageKey(host));
    const parsed = raw ? (JSON.parse(raw) as BagLine[]) : [];
    return Array.isArray(parsed) ? parsed : [];
  } catch {
    return [];
  }
}

export function saveBag(host: string, bag: BagLine[]): void {
  window.localStorage.setItem(storageKey(host), JSON.stringify(bag));
}

/** Selos do item a partir das tags do catálogo. */
const TAGS: Record<string, 'menu.tagVegan' | 'menu.tagGlutenFree' | 'menu.tagSpicy' | 'menu.tagNew' | 'menu.tagBestSeller'> = {
  vegano: 'menu.tagVegan',
  vegan: 'menu.tagVegan',
  'sem gluten': 'menu.tagGlutenFree',
  'sem glúten': 'menu.tagGlutenFree',
  picante: 'menu.tagSpicy',
  novo: 'menu.tagNew',
  'mais pedido': 'menu.tagBestSeller',
  destaque: 'menu.tagBestSeller',
};

export function badgeKeys(tags: string[]) {
  return [...new Set(tags.map((tag) => TAGS[tag.trim().toLowerCase()]).filter((k): k is NonNullable<typeof k> => !!k))];
}

export function normalize(text: string): string {
  return text
    .normalize('NFD')
    .replace(/[̀-ͯ]/g, '')
    .toLowerCase();
}
