import { ApiError, getGetStorefrontAdminQueryKey, okData, useGetStorefrontAdmin, type StorefrontAdminDto } from '@mawi/api-client';
import { useQueryClient } from '@tanstack/react-query';

/** Loja da empresa (uma por empresa). `null` quando ainda não foi criada (a API responde 404). */
export function useStore(): { store: StorefrontAdminDto | null | undefined; loading: boolean; error: boolean; refresh: () => Promise<void> } {
  const query = useGetStorefrontAdmin({ query: { retry: (count, e) => !(e instanceof ApiError && e.status === 404) && count < 2 } });
  const queryClient = useQueryClient();
  const notFound = query.error instanceof ApiError && query.error.status === 404;
  return {
    store: notFound ? null : okData(query.data),
    loading: query.isLoading,
    error: query.isError && !notFound,
    refresh: () => queryClient.invalidateQueries({ queryKey: getGetStorefrontAdminQueryKey() }),
  };
}

/** Mensagem do servidor (validação, domínio em uso) ou a mensagem genérica. */
export function apiMessage(e: unknown, fallback: string): string {
  return e instanceof ApiError ? (e.problem.detail ?? e.message ?? fallback) : fallback;
}

/** Endereço público da loja para o botão "Abrir loja". */
export function storeUrl(store: StorefrontAdminDto): string {
  const host = store.customDomain || store.primaryDomain;
  return host.startsWith('http') ? host : `https://${host}`;
}

const SLUG = /^[a-z0-9]+(?:-[a-z0-9]+)*$/;
export const isSlug = (v: string) => SLUG.test(v);

/** Links de menu: só caminhos da própria loja ou https (o mesmo filtro da loja). */
export const isMenuUrl = (v: string) => v.startsWith('/') || v.startsWith('https://');

export function isJsonObject(v: string): boolean {
  try {
    const parsed: unknown = JSON.parse(v || '{}');
    return !!parsed && typeof parsed === 'object' && !Array.isArray(parsed);
  } catch {
    return false;
  }
}
