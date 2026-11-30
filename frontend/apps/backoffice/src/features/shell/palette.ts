/** Busca universal (F1-FE-10): funções puras da paleta Ctrl+K. */

export type PaletteKind = 'screen' | 'action' | 'customer' | 'item' | 'order' | 'serviceOrder';

export interface PaletteEntry {
  key: string;
  kind: PaletteKind;
  label: string;
  detail?: string | null;
  href: string;
}

/** Minúsculas e sem acento, para "orcamento" achar "Orçamento". */
export function normalize(text: string): string {
  return text.normalize('NFD').replace(/[̀-ͯ]/g, '').toLowerCase().trim();
}

/** Telas e ações cujo nome contém todas as palavras digitadas (vazio → todas). */
export function matchEntries(entries: PaletteEntry[], query: string, limit = 8): PaletteEntry[] {
  const words = normalize(query).split(/\s+/).filter(Boolean);
  if (words.length === 0) return entries.slice(0, limit);
  return entries.filter((e) => words.every((w) => normalize(`${e.label} ${e.detail ?? ''}`).includes(w))).slice(0, limit);
}

/** Próximo índice ao navegar pela lista com as setas (dá a volta). */
export function moveIndex(current: number, delta: number, size: number): number {
  if (size === 0) return 0;
  return (current + delta + size) % size;
}

/** Busca no servidor só a partir de 2 caracteres. */
export function shouldSearch(query: string): boolean {
  return query.trim().length >= 2;
}

/** Atalho de abertura: Ctrl+K (Windows/Linux) ou Cmd+K (Mac). */
export function isPaletteShortcut(e: Pick<KeyboardEvent, 'key' | 'ctrlKey' | 'metaKey'>): boolean {
  return e.key.toLowerCase() === 'k' && (e.ctrlKey || e.metaKey);
}

const ESTABLISHMENT_KEY = 'orbe.establishment';
// Fica no objeto global: o layout raiz (cliente HTTP) e o shell do painel podem estar em pacotes JS separados.
const shared = globalThis as { __orbeActiveTenant?: string };

/** Empresa do usuário logado: a unidade guardada só vale para ela (troca de empresa não leva a unidade junto). */
export function setActiveTenant(tenantId: string | undefined): void {
  shared.__orbeActiveTenant = tenantId;
}

/** Unidade ativa guardada no aparelho para a empresa atual; enviada como X-Establishment-Id. */
export function readEstablishment(): string | undefined {
  const activeTenant = shared.__orbeActiveTenant;
  if (typeof window === 'undefined' || !activeTenant) return undefined;
  const [tenant, id] = (window.localStorage.getItem(ESTABLISHMENT_KEY) ?? '').split(':');
  return tenant === activeTenant && id ? id : undefined;
}

export function writeEstablishment(id: string | null): void {
  const activeTenant = shared.__orbeActiveTenant;
  if (typeof window === 'undefined' || !activeTenant) return;
  if (id) window.localStorage.setItem(ESTABLISHMENT_KEY, `${activeTenant}:${id}`);
  else window.localStorage.removeItem(ESTABLISHMENT_KEY);
}
