import { describe, expect, it } from 'vitest';
import { parseStoreHost } from './host';

describe('parseStoreHost', () => {
  it('subdomínio da plataforma', () => {
    expect(parseStoreHost('pizzariadojoao.orbe.app')).toEqual({ kind: 'subdomain', slug: 'pizzariadojoao', host: 'pizzariadojoao.orbe.app' });
  });

  it('subdomínios reservados não são lojas', () => {
    expect(parseStoreHost('app.orbe.app').kind).toBe('platform');
    expect(parseStoreHost('api.orbe.app').kind).toBe('platform');
  });

  it('domínio próprio sem www', () => {
    expect(parseStoreHost('www.PizzariaDoJoao.com.br:443')).toEqual({ kind: 'custom-domain', host: 'pizzariadojoao.com.br' });
  });

  it('desenvolvimento com *.localhost', () => {
    expect(parseStoreHost('demo.localhost:3001')).toMatchObject({ kind: 'subdomain', slug: 'demo' });
    expect(parseStoreHost('localhost:3001').kind).toBe('platform');
  });
});
