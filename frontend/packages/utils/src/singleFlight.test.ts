import { describe, expect, it } from 'vitest';
import { createSingleFlight } from './singleFlight';

describe('createSingleFlight (renovação de sessão no BFF)', () => {
  it('chamadas simultâneas com a mesma chave executam uma vez e recebem o mesmo resultado', async () => {
    const flight = createSingleFlight<string>(10_000);
    let calls = 0;
    const run = () => new Promise<string>((resolve) => setTimeout(() => resolve(`novo-${++calls}`), 5));
    const results = await Promise.all([1, 2, 3, 4].map(() => flight('refresh-a', run, 1000)));
    expect(calls).toBe(1);
    expect(new Set(results)).toEqual(new Set(['novo-1']));
  });

  it('quem chega logo depois com o token antigo reaproveita; depois do prazo executa de novo', async () => {
    const flight = createSingleFlight<number>(10_000);
    let calls = 0;
    const run = async () => ++calls;
    expect(await flight('t', run, 0)).toBe(1);
    expect(await flight('t', run, 9_000)).toBe(1);
    expect(await flight('t', run, 20_001)).toBe(2);
  });

  it('chaves diferentes não se misturam e falha não fica guardada', async () => {
    const flight = createSingleFlight<string>(10_000);
    expect(await flight('a', async () => 'A', 0)).toBe('A');
    expect(await flight('b', async () => 'B', 0)).toBe('B');
    await expect(flight('c', () => Promise.reject(new Error('rede')), 0)).rejects.toThrow('rede');
    await Promise.resolve();
    expect(await flight('c', async () => 'C', 1)).toBe('C');
  });
});
