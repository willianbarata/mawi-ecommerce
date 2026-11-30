import 'server-only';
import {
  ApiError,
  configureApiClient,
  getPublicMenu,
  okData,
  publicCatalogCategories,
  publicCatalogFacets,
  publicCatalogProduct,
  publicCatalogProducts,
  publicStorefront,
  publicStorefrontPage,
  publicStorefrontPolicies,
  publicStorefrontPolicy,
  type PublicCatalogFacetsParams,
  type PublicCatalogProductsParams,
} from '@orbe/api-client';
import { cache } from 'react';

/**
 * Leitura da API pública no servidor (SSR/ISR). O tenant é resolvido pela API a partir do host da loja,
 * enviado em X-Forwarded-Host — nunca por parâmetro (docs/10 §6.2).
 */
configureApiClient({ baseUrl: process.env.ORBE_API_URL ?? 'http://localhost:5080' });

const REVALIDATE_SECONDS = 30;

const init = (host: string): RequestInit => ({
  headers: { 'X-Forwarded-Host': host },
  next: { revalidate: REVALIDATE_SECONDS, tags: [`store:${host}`] },
});

/** 404 da API vira undefined (loja, página ou produto inexistente); outros erros sobem para o error boundary. */
async function orUndefined<T>(call: Promise<T>): Promise<T | undefined> {
  try {
    return await call;
  } catch (error) {
    if (error instanceof ApiError && error.status === 404) return undefined;
    throw error;
  }
}

export const getStore = cache(async (host: string) => okData(await orUndefined(publicStorefront(init(host)))));

export const getStorePage = cache(async (host: string, slug: string) => okData(await orUndefined(publicStorefrontPage(slug, init(host)))));

export const getPolicies = cache(async (host: string) => okData(await orUndefined(publicStorefrontPolicies(init(host)))) ?? []);

export const getPolicy = cache(async (host: string, type: string) => okData(await orUndefined(publicStorefrontPolicy(type, init(host)))));

export const getCategories = cache(async (host: string) => okData(await orUndefined(publicCatalogCategories(undefined, init(host)))) ?? []);

export async function getProducts(host: string, params: PublicCatalogProductsParams) {
  return okData(await orUndefined(publicCatalogProducts(params, init(host)))) ?? { items: [], page: 1, pageSize: params.pageSize ?? 24, totalCount: 0 };
}

/** Faixa de preço e opções de variação da busca/categoria, para os filtros (F4-FE-02). */
export async function getFacets(host: string, params: PublicCatalogFacetsParams) {
  return okData(await orUndefined(publicCatalogFacets(params, init(host))));
}

export const getProduct = cache(async (host: string, slugOrId: string) => okData(await orUndefined(publicCatalogProduct(slugOrId, undefined, init(host)))));

/** Cardápio digital (F5): revalida rápido porque pausa da loja e disponibilidade mudam durante o expediente. */
export const getMenu = cache(async (host: string) =>
  okData(await orUndefined(getPublicMenu({ headers: { 'X-Forwarded-Host': host }, next: { revalidate: 10, tags: [`menu:${host}`] } }))));
