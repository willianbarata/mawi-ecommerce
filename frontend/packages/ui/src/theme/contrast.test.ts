import { contrastRatio, ensureAccessible, meetsAA } from './contrast';
import { createOrbeTheme } from './createOrbeTheme';

describe('contraste WCAG', () => {
  it('calcula razão de contraste conhecida', () => {
    expect(contrastRatio('#000000', '#ffffff')).toBeCloseTo(21, 0);
    expect(contrastRatio('#ffffff', '#ffffff')).toBeCloseTo(1, 5);
  });

  it('ajusta cor clara demais para atingir AA preservando o matiz', () => {
    const yellow = '#ffeb3b';
    expect(meetsAA(yellow, '#ffffff')).toBe(false);
    const fixed = ensureAccessible('#4fc3f7');
    expect(meetsAA(fixed)).toBe(true);
  });

  it('mantém cor que já atende', () => {
    expect(ensureAccessible('#1565c0')).toBe('#1565c0');
  });

  it('o tema usa a cor da marca com texto de contraste adequado', () => {
    const theme = createOrbeTheme({ primary: '#d32f2f' });
    expect(theme.palette.primary.main).toBe('#d32f2f');
    expect(meetsAA(theme.palette.primary.main, theme.palette.primary.contrastText)).toBe(true);
    expect(theme.orbe.touchTarget).toBe(48);
  });
});
