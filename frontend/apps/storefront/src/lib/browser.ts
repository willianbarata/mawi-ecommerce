import { configureApiClient } from '@orbe/api-client';

/**
 * No navegador a API é chamada na mesma origem da loja (/api/v1 → proxy do Next em next.config.ts),
 * então o host da loja segue em X-Forwarded-Host e não há CORS. No servidor, lib/api.ts aponta direto para a API.
 */
if (typeof window !== 'undefined') configureApiClient({ baseUrl: '' });

const key = (storefrontId: string) => `orbe.cart.${storefrontId}`;

/** Token anônimo do carrinho, um por loja, guardado no aparelho do comprador. */
export function cartToken(storefrontId: string): string {
  const existing = window.localStorage.getItem(key(storefrontId));
  if (existing) return existing;
  const token = crypto.randomUUID();
  window.localStorage.setItem(key(storefrontId), token);
  return token;
}

/** Depois do pedido o carrinho fica vazio no servidor; um token novo evita reaproveitar a sessão antiga. */
export function resetCartToken(storefrontId: string): void {
  window.localStorage.removeItem(key(storefrontId));
}
