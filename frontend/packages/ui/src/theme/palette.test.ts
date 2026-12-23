import { describe, expect, it } from 'vitest';
import { contrastRatio, hexToRgb } from './contrast';
import { paletteFrom, suggestPalette } from './palette';

/** Imagem de teste: fundo com faixas horizontais de cor no miolo (a borda fica com o fundo). */
function image(background: string, stripes: [color: string, rows: number][], size = 40, alpha = 255) {
  const data = new Uint8ClampedArray(size * size * 4);
  const rows = stripes.flatMap(([color, n]) => Array<string>(n).fill(color));
  for (let y = 0; y < size; y++) {
    for (let x = 0; x < size; x++) {
      const inside = x > 0 && x < size - 1 && y > 0 && y <= rows.length;
      data.set([...hexToRgb(inside ? rows[y - 1]! : background), alpha], (y * size + x) * 4);
    }
  }
  return suggestPalette(data, size, size);
}

describe('suggestPalette', () => {
  it('sugere as cores do logo com contraste para texto', () => {
    const p = image('#fdf8f2', [['#f4a6b0', 14], ['#b8d2e7', 8], ['#5e4b41', 3]])!;
    expect(p.background).toBe('#fdf8f2');
    expect(p.found).toEqual(expect.arrayContaining(['#f4a6b0', '#b8d2e7']));
    expect(p.found[0]).toBe('#f4a6b0');
    expect(p.secondary).toBe('#b8d2e7');
    expect(contrastRatio(p.primary, '#ffffff')).toBeGreaterThanOrEqual(4.5);
    expect(contrastRatio(p.accent, p.background)).toBeGreaterThanOrEqual(4.5);
    expect(contrastRatio(p.text, p.background)).toBeGreaterThanOrEqual(7);
  });

  it('troca fundo escuro por branco', () => {
    expect(image('#101010', [['#e53935', 10]])!.background).toBe('#ffffff');
  });

  it('usa a própria cor como secundária quando a imagem só tem uma', () => {
    const p = image('#ffffff', [['#1565c0', 10]])!;
    expect(p.found).toEqual(['#1565c0']);
    expect(p.secondary).toBe(p.primary);
  });

  it('não sugere nada para imagem sem cor ou transparente', () => {
    expect(image('#ffffff', [['#444444', 10]])).toBeNull();
    expect(image('#e53935', [], 10, 0)).toBeNull();
  });

  it('refaz a paleta em torno de outra cor encontrada', () => {
    const base = image('#ffffff', [['#e53935', 14], ['#1565c0', 6]])!;
    const p = paletteFrom('#1565c0', base);
    expect(p.primary).toBe('#1565c0');
    expect(p.secondary).toBe('#e53935');
  });
});
