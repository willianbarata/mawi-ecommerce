import { describe, expect, it } from 'vitest';
import type { StorefrontAdminDto } from '@mawi/api-client';
import { googleFeedUrl, isJsonObject, isMenuUrl, isSlug, storeUrl } from './store';

describe('configuração da loja virtual', () => {
  it('endereço de página: minúsculas, números e hífen', () => {
    expect(isSlug('quem-somos')).toBe(true);
    expect(isSlug('home')).toBe(true);
    expect(isSlug('Quem Somos')).toBe(false);
    expect(isSlug('-x')).toBe(false);
    expect(isSlug('a--b')).toBe(false);
  });

  it('links de menu só da própria loja ou https (o mesmo filtro da loja)', () => {
    expect(isMenuUrl('/c/camisetas')).toBe(true);
    expect(isMenuUrl('https://instagram.com/loja')).toBe(true);
    expect(isMenuUrl('javascript:alert(1)')).toBe(false);
    expect(isMenuUrl('http://inseguro.com')).toBe(false);
  });

  it('configurações do bloco precisam ser um objeto JSON', () => {
    expect(isJsonObject('{"limit": 8}')).toBe(true);
    expect(isJsonObject('')).toBe(true);
    expect(isJsonObject('[1,2]')).toBe(false);
    expect(isJsonObject('{limit: 8')).toBe(false);
  });

  it('abrir loja usa o domínio próprio quando existe', () => {
    const base = { primaryDomain: 'bella.mawi.app', customDomain: null } as Parameters<typeof storeUrl>[0];
    expect(storeUrl(base)).toBe('https://bella.mawi.app');
    expect(storeUrl({ ...base, customDomain: 'www.bella.com.br' })).toBe('https://www.bella.com.br');
  });

  it('link do Google usa o domínio próprio e só leva idade e gênero quando escolhidos', () => {
    const store = { primaryDomain: 'loja.mawi.app', customDomain: 'mawibaby.com' } as StorefrontAdminDto;
    const base = 'https://mawibaby.com/api/v1/public/ecommerce/feeds/google-merchant.xml';
    expect(googleFeedUrl(store, '', '')).toBe(base);
    expect(googleFeedUrl(store, 'kids', 'unisex')).toBe(`${base}?ageGroup=kids&gender=unisex`);
  });
});
