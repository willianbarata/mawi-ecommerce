import Button from '@mui/material/Button';
import { render, screen } from '@testing-library/react';
import { describe, expect, it } from 'vitest';
import { MawiThemePreview, MawiThemeProvider } from './MawiThemeProvider';

describe('MawiThemePreview', () => {
  it('mostra a marca escolhida, e não a do painel em volta', () => {
    render(
      <MawiThemeProvider brand={{ primary: '#c2185b' }}>
        <Button variant="contained">Painel</Button>
        <MawiThemePreview brand={{ primary: '#3949ab' }}>
          <Button variant="contained">Loja</Button>
        </MawiThemePreview>
      </MawiThemeProvider>,
    );
    // Dentro da prévia a cor é direta; variável CSS (--mui-*) apontaria para a marca do painel.
    const css = [...document.styleSheets].flatMap((s) => [...s.cssRules].map((r) => r.cssText));
    const rules = (el: HTMLElement) => css.filter((r) => [...el.classList].some((c) => c.startsWith('css-') && r.includes(c))).join('\n');
    expect(rules(screen.getByRole('button', { name: 'Loja' }))).toMatch(/#3949ab|rgb\(57, 73, 171\)/);
    expect(rules(screen.getByRole('button', { name: 'Loja' }))).not.toContain('--mui-palette-primary-main');
    expect(rules(screen.getByRole('button', { name: 'Painel' }))).toContain('--mui-palette-primary-main');
  });
});
