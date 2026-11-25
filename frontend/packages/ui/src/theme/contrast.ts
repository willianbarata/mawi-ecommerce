/**
 * Utilitários de contraste WCAG 2.2 (docs/50 §3.1): a cor da marca do tenant só é aceita
 * se o texto sobre ela tiver contraste ≥ 4,5:1; caso contrário sugerimos um tom ajustado.
 */

export const WCAG_AA = 4.5;

type Rgb = [number, number, number];

export function hexToRgb(hex: string): Rgb {
  const clean = hex.replace('#', '');
  const full = clean.length === 3 ? [...clean].map((c) => c + c).join('') : clean;
  if (!/^[0-9a-fA-F]{6}$/.test(full)) throw new Error(`Cor inválida: ${hex}`);
  return [0, 2, 4].map((i) => parseInt(full.slice(i, i + 2), 16)) as Rgb;
}

export function rgbToHex([r, g, b]: Rgb): string {
  return `#${[r, g, b].map((v) => Math.round(Math.min(255, Math.max(0, v))).toString(16).padStart(2, '0')).join('')}`;
}

function channel(v: number): number {
  const s = v / 255;
  return s <= 0.03928 ? s / 12.92 : ((s + 0.055) / 1.055) ** 2.4;
}

export function luminance(hex: string): number {
  const [r, g, b] = hexToRgb(hex);
  return 0.2126 * channel(r) + 0.7152 * channel(g) + 0.0722 * channel(b);
}

export function contrastRatio(a: string, b: string): number {
  const [l1, l2] = [luminance(a), luminance(b)].sort((x, y) => y - x) as [number, number];
  return (l1 + 0.05) / (l2 + 0.05);
}

/** Texto (branco ou quase preto) com melhor contraste sobre a cor. */
export function bestTextColor(background: string): string {
  return contrastRatio(background, '#ffffff') >= contrastRatio(background, '#1a1a1a') ? '#ffffff' : '#1a1a1a';
}

export function meetsAA(background: string, text = bestTextColor(background)): boolean {
  return contrastRatio(background, text) >= WCAG_AA;
}

/**
 * Escurece (ou clareia) a cor até atingir AA com texto branco (ou escuro), preservando o matiz.
 * Retorna a própria cor se já atende.
 */
export function ensureAccessible(hex: string): string {
  if (meetsAA(hex)) return hex;
  const rgb = hexToRgb(hex);
  const darken = luminance(hex) > 0.18;
  for (let step = 1; step <= 20; step++) {
    const factor = darken ? 1 - step * 0.05 : 1 + step * 0.05;
    const candidate = rgbToHex(rgb.map((v) => (darken ? v * factor : v + (255 - v) * (factor - 1))) as Rgb);
    if (meetsAA(candidate)) return candidate;
  }
  return darken ? '#1a1a1a' : '#ffffff';
}
