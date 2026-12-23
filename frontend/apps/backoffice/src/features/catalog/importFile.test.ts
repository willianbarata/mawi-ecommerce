import type { ImportPreviewItem } from '@mawi/api-client';
import { describe, expect, it } from 'vitest';
import { addPhotos, decodeCsv, imageMap, isSpreadsheet, itemStock, planPhotos, uploadPhotos } from './importFile';

const item = (sku: string, photos: string[]): ImportPreviewItem => ({ line: 2, sku, name: sku, isNew: true, price: 1, category: null, stock: null, variants: [], photos });
const file = (name: string) => new File(['x'], name);

describe('importação de produtos', () => {
  it('CA-CAT-12: lê o CSV do Excel em Windows-1252 com o acento certo', () => {
    expect(decodeCsv(Uint8Array.from([0x53, 0x61, 0x6e, 0x64, 0xe1, 0x6c, 0x69, 0x61]))).toBe('Sandália');
    expect(decodeCsv(new TextEncoder().encode('Sandália'))).toBe('Sandália');
  });

  it('reconhece uma planilha do Excel escolhida por engano', () => {
    expect(isSpreadsheet(Uint8Array.from([0x50, 0x4b, 3, 4]))).toBe(true);
    expect(isSpreadsheet(new TextEncoder().encode('nome;preco'))).toBe(false);
  });

  it('CA-CAT-11: envia só as fotos citadas, uma vez cada, e aponta as que faltam', () => {
    const photos = addPhotos(new Map(), [file('A.JPG'), file('sobra.jpg')]);
    const plan = planPhotos([item('1', ['a.jpg', 'b.jpg']), item('2', ['a.jpg'])], photos);
    expect(plan.toUpload.map((f) => f.name)).toEqual(['A.JPG']);
    expect(plan.missing.map((m) => [m.item.sku, m.names])).toEqual([['1', ['b.jpg']]]);
  });

  it('tentar de novo reenvia só as fotos que falharam', async () => {
    const files = ['a', 'b', 'c', 'd', 'e'].map(file);
    const uploaded = new Map<File, string>();
    const sent: string[] = [];
    let offline = true;
    const upload = async (f: File) => {
      sent.push(f.name);
      if (offline && f.name === 'c') throw new Error('sem internet');
      return `id-${f.name}`;
    };
    const progress: number[] = [];

    expect((await uploadPhotos(files, uploaded, upload, (n) => progress.push(n))).map((f) => f.name)).toEqual(['c']);
    expect(progress.at(-1)).toBe(5);
    offline = false;
    sent.length = 0;
    expect(await uploadPhotos(files, uploaded, upload, () => {})).toEqual([]);
    expect(sent).toEqual(['c']);
    expect(imageMap(files, uploaded)).toEqual({ a: 'id-a', b: 'id-b', c: 'id-c', d: 'id-d', e: 'id-e' });
  });

  it('soma as peças dos tamanhos', () => {
    const v = (stock: number | null) => ({ label: 'P', sku: null, price: null, stock });
    expect(itemStock({ ...item('1', []), variants: [v(2), v(null), v(1)] })).toBe(3);
    expect(itemStock({ ...item('1', []), stock: 4 })).toBe(4);
  });
});
