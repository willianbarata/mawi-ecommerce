import { ptBR, type Messages } from './messages';
import type { Terminology } from './terminology';

export * from './messages';
export * from './terminology';

type Join<K, P> = K extends string ? (P extends string ? `${K}.${P}` : never) : never;
type Paths<T> = T extends string ? never : { [K in keyof T]: K extends string ? (T[K] extends string ? K : Join<K, Paths<T[K]>>) : never }[keyof T];

/** Chaves válidas de mensagem, ex.: "common.save", "nav.customers". */
export type MessageKey = Paths<Messages>;

/**
 * Cria a função de tradução com terminologia e parâmetros:
 * t('nav.customers') → "Pacientes" (perfil saúde); t('validation.min', { min: 1 }) → "O valor mínimo é 1."
 * Os apps Next.js usam next-intl com o mesmo dicionário; esta função serve fora do React e nos testes.
 */
export function createTranslator(terminology: Terminology, messages: Messages = ptBR) {
  return (key: MessageKey, params: Record<string, string | number> = {}): string => {
    const raw = key.split('.').reduce<unknown>((node, part) => (node as Record<string, unknown> | undefined)?.[part], messages);
    if (typeof raw !== 'string') return key;
    return raw.replace(/\{([\w.]+)\}/g, (_, name: string) => {
      if (name.startsWith('term.')) return terminology[name.slice(5) as keyof Terminology] ?? name;
      return String(params[name] ?? `{${name}}`);
    });
  };
}

/**
 * Substitui `{term.x}` no dicionário inteiro pela terminologia do tenant.
 * Necessário para next-intl (ICU não aceita nomes com ponto) — aplicar no servidor, por requisição.
 */
export function applyTerminology<T>(messages: T, terminology: Terminology): T {
  const walk = (node: unknown): unknown => {
    if (typeof node === 'string') {
      return node.replace(/\{term\.(\w+)\}/g, (_, name: string) => terminology[name as keyof Terminology] ?? name);
    }
    if (node && typeof node === 'object') {
      return Object.fromEntries(Object.entries(node).map(([k, v]) => [k, walk(v)]));
    }
    return node;
  };
  return walk(messages) as T;
}
