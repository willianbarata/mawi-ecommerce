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

const buyerKey = (storefrontId: string) => `orbe.buyer.${storefrontId}`;

/** Sessão do comprador identificado por código (token só vale nesta loja). */
export interface BuyerSession {
  token: string;
  customerId: string;
  name: string;
  email: string | null;
  phone: string | null;
}

export function getBuyer(storefrontId: string): BuyerSession | null {
  try {
    const raw = window.localStorage.getItem(buyerKey(storefrontId));
    return raw ? (JSON.parse(raw) as BuyerSession) : null;
  } catch {
    return null;
  }
}

export function setBuyer(storefrontId: string, session: BuyerSession): void {
  window.localStorage.setItem(buyerKey(storefrontId), JSON.stringify(session));
}

export function clearBuyer(storefrontId: string): void {
  window.localStorage.removeItem(buyerKey(storefrontId));
}
