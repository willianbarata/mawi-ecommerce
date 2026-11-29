/**
 * Complementos de produto (massa, borda, sabores de pizza, adicionais) — lógica compartilhada pela loja/cardápio,
 * pelo app do garçom e pelo PDV. Tipos estruturais: aceitam os DTOs gerados do cardápio público.
 * Valores aqui são só estimativa para a tela; o servidor recalcula tudo.
 */
export interface ModifierOptionLike {
  id: string;
  name: string;
  price: number;
  available: boolean;
  variantPrices?: { variantId: string; price: number }[] | null;
}

export interface ModifierGroupLike {
  id: string;
  name: string;
  min: number;
  max: number;
  allowRepeat: boolean;
  pricing: string;
  kind?: string | null;
  options: ModifierOptionLike[];
  variantLimits?: { variantId: string; max: number }[] | null;
}

export interface MenuItemLike {
  id: string;
  name: string;
  description?: string | null;
  medium?: string | null;
  price: number;
  available: boolean;
  variants: { id: string; label: string; price: number; available: boolean }[];
  modifierGroups: ModifierGroupLike[];
}

export interface ModifierChoice {
  groupId: string;
  optionId: string;
  quantity: number;
}

/** Escolha por grupo: opção → quantidade. */
export type ModifierSelection = Record<string, Record<string, number>>;

export function groupCount(selection: ModifierSelection, groupId: string): number {
  return Object.values(selection[groupId] ?? {}).reduce((sum, q) => sum + q, 0);
}

/** Grupos que ainda não atingiram o mínimo (ex.: massa da pizza não escolhida). */
export function pendingGroups(groups: ModifierGroupLike[], selection: ModifierSelection): ModifierGroupLike[] {
  return groups.filter((g) => groupCount(selection, g.id) < g.min);
}

/** Pode somar mais uma unidade da opção sem passar do máximo nem repetir quando o grupo não deixa. */
export function canIncrement(group: ModifierGroupLike, selection: ModifierSelection, optionId: string): boolean {
  const current = selection[group.id]?.[optionId] ?? 0;
  if (!group.allowRepeat && current >= 1) return false;
  return groupCount(selection, group.id) < group.max;
}

/** Grupo de escolha única: trocar a opção substitui a anterior. */
export function choose(group: ModifierGroupLike, selection: ModifierSelection, optionId: string, quantity: number): ModifierSelection {
  const next = group.max === 1 ? {} : { ...(selection[group.id] ?? {}) };
  if (quantity <= 0) delete next[optionId];
  else next[optionId] = quantity;
  return { ...selection, [group.id]: next };
}

/**
 * Estimativa do acréscimo só para exibir na tela (soma, maior ou média, como no catálogo).
 * O valor cobrado é sempre recalculado no servidor.
 */
export function estimateExtra(groups: ModifierGroupLike[], selection: ModifierSelection): number {
  let extra = 0;
  for (const g of groups) {
    const prices: number[] = [];
    for (const [optionId, quantity] of Object.entries(selection[g.id] ?? {})) {
      const option = g.options.find((o) => o.id === optionId);
      if (option) for (let i = 0; i < quantity; i++) prices.push(option.price);
    }
    if (prices.length === 0) continue;
    if (g.pricing === 'Highest') extra += Math.max(...prices);
    else if (g.pricing === 'Average') extra += Math.round((prices.reduce((a, b) => a + b, 0) / prices.length) * 100) / 100;
    else extra += prices.reduce((a, b) => a + b, 0);
  }
  return extra;
}

export function toChoices(selection: ModifierSelection): ModifierChoice[] {
  return Object.entries(selection).flatMap(([groupId, options]) =>
    Object.entries(options)
      .filter(([, quantity]) => quantity > 0)
      .map(([optionId, quantity]) => ({ groupId, optionId, quantity })),
  );
}

/**
 * Grupo de complementos ajustado ao tamanho escolhido (F5-FE-02): preço do sabor e nº máximo de sabores
 * do tamanho. Só para exibir — o servidor recalcula tudo no pedido.
 */
export function forVariant<G extends ModifierGroupLike>(group: G, variantId: string | null): G {
  if (!variantId) return group;
  const limit = group.variantLimits?.find((l) => l.variantId === variantId)?.max;
  return {
    ...group,
    max: limit ?? group.max,
    options: group.options.map((o) => ({ ...o, price: o.variantPrices?.find((p) => p.variantId === variantId)?.price ?? o.price })),
  };
}

/** Estimativa do preço unitário (tamanho + complementos) só para a tela. */
export function estimateUnit(item: MenuItemLike, variantId: string | null, selection: ModifierSelection): number {
  const base = variantId ? (item.variants.find((v) => v.id === variantId)?.price ?? item.price) : item.price;
  const groups = item.modifierGroups.map((g) => forVariant(g, variantId));
  return Math.round((base + estimateExtra(groups, selection)) * 100) / 100;
}

/** "Sabores: Calabresa, Camarão · Borda: Catupiry". */
export function describeSelection(item: MenuItemLike, variantId: string | null, selection: ModifierSelection): string | null {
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
