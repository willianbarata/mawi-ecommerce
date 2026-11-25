export const ITEM_TYPES: Record<string, string> = {
  Product: 'Produto',
  Service: 'Serviço',
  Kit: 'Kit/Combo',
  Ingredient: 'Insumo',
};

export const UNITS: Record<string, string> = {
  UN: 'Unidade',
  KG: 'Quilo',
  G: 'Grama',
  L: 'Litro',
  ML: 'Mililitro',
  M: 'Metro',
  M2: 'Metro quadrado',
  M3: 'Metro cúbico',
  CX: 'Caixa',
  PCT: 'Pacote',
  PAR: 'Par',
  HR: 'Hora',
  DZ: 'Dúzia',
};

export const CHANNELS: Record<string, string> = {
  pos: 'PDV',
  ecommerce: 'Loja virtual',
  menu: 'Cardápio',
  scheduling: 'Agenda',
  serviceorders: 'Ordem de serviço',
};

export const ORIGINS = [
  '0 — Nacional',
  '1 — Estrangeira (importação direta)',
  '2 — Estrangeira (mercado interno)',
  '3 — Nacional, 40% a 70% importado',
  '4 — Nacional, processo produtivo básico',
  '5 — Nacional, até 40% importado',
  '6 — Estrangeira sem similar (importação direta)',
  '7 — Estrangeira sem similar (mercado interno)',
  '8 — Nacional, mais de 70% importado',
];

/** Margem sobre o preço de venda (%), ou null sem custo. */
export function marginPercent(price: number, cost?: number | null): number | null {
  if (!cost || price <= 0) return null;
  return Math.round(((price - cost) / price) * 1000) / 10;
}
