import { WCAG_AA, contrastRatio, hexToRgb, luminance, rgbToHex } from './contrast';

/** Cores da loja sugeridas a partir de uma imagem (logo, foto de perfil, print). */
export interface SuggestedPalette {
  primary: string;
  secondary: string;
  accent: string;
  background: string;
  text: string;
  /** Cores fortes encontradas na imagem, da mais presente para a menos (como estão na imagem). */
  found: string[];
}

const WHITE = '#ffffff';
const DEFAULT_TEXT = '#212121';
const HUE_BINS = 24;
/** Diferença mínima entre os canais para um pixel contar como "cor" (e não cinza, creme ou branco). */
const MIN_CHROMA = 28;
/** Texto corrido: contraste AAA. */
const TEXT_CONTRAST = 7;
const MAX_FOUND = 5;

interface Bucket { r: number; g: number; b: number; weight: number }

const emptyBucket = (): Bucket => ({ r: 0, g: 0, b: 0, weight: 0 });

function add(bucket: Bucket, r: number, g: number, b: number, weight: number): void {
  bucket.r += r * weight;
  bucket.g += g * weight;
  bucket.b += b * weight;
  bucket.weight += weight;
}

const average = (x: Bucket): string => rgbToHex([x.r / x.weight, x.g / x.weight, x.b / x.weight]);

function hue(r: number, g: number, b: number, max: number, chroma: number): number {
  const h = max === r ? ((g - b) / chroma + 6) % 6 : max === g ? (b - r) / chroma + 2 : (r - g) / chroma + 4;
  return h * 60;
}

/** Escurece preservando o matiz até ter o contraste pedido sobre todos os fundos. */
export function darkenFor(hex: string, backgrounds: string[], ratio: number): string {
  const rgb = hexToRgb(hex);
  for (let factor = 1; factor > 0; factor -= 0.02) {
    const candidate = rgbToHex([rgb[0] * factor, rgb[1] * factor, rgb[2] * factor]);
    if (backgrounds.every((bg) => contrastRatio(candidate, bg) >= ratio)) return candidate;
  }
  return '#000000';
}

/** Monta as cores da loja em torno de uma cor de marca, já com contraste WCAG AA. */
export function paletteFrom(brand: string, base: Pick<SuggestedPalette, 'background' | 'text' | 'found'>): SuggestedPalette {
  const primary = darkenFor(brand, [WHITE, base.background], WCAG_AA);
  return { ...base, primary, secondary: base.found.find((c) => c !== brand) ?? primary, accent: primary };
}

/**
 * Lê os pixels RGBA e sugere a paleta. `null` quando a imagem não tem cor (preto e branco ou transparente).
 * O fundo só é aproveitado se for claro: fundo escuro deixaria as fotos dos produtos sem destaque.
 */
export function suggestPalette(pixels: ArrayLike<number>, width: number, height: number): SuggestedPalette | null {
  const hues = Array.from({ length: HUE_BINS }, emptyBucket);
  const edges = new Map<number, Bucket>();
  const darks = emptyBucket();
  let opaque = 0;
  let edgeCount = 0;

  for (let y = 0; y < height; y++) {
    for (let x = 0; x < width; x++) {
      const i = (y * width + x) * 4;
      if (pixels[i + 3]! < 128) continue;
      const r = pixels[i]!;
      const g = pixels[i + 1]!;
      const b = pixels[i + 2]!;
      const max = Math.max(r, g, b);
      const chroma = max - Math.min(r, g, b);
      opaque++;

      if (x === 0 || y === 0 || x === width - 1 || y === height - 1) {
        const key = ((r >> 4) << 8) | ((g >> 4) << 4) | (b >> 4);
        const edge = edges.get(key) ?? emptyBucket();
        add(edge, r, g, b, 1);
        edges.set(key, edge);
        edgeCount++;
      }
      if (max < 130) add(darks, r, g, b, 1);
      if (chroma >= MIN_CHROMA && max > 50) {
        add(hues[Math.floor(hue(r, g, b, max, chroma) / (360 / HUE_BINS)) % HUE_BINS]!, r, g, b, chroma);
      }
    }
  }

  const total = hues.reduce((sum, h) => sum + h.weight, 0);
  if (opaque === 0 || total / opaque < 0.5) return null;

  // Cada pico absorve os vizinhos: um degradê conta como uma cor só.
  const found: string[] = [];
  const left = hues.map((h) => h.weight);
  while (found.length < MAX_FOUND) {
    const peak = left.indexOf(Math.max(...left));
    if (left[peak]! < total * 0.04) break;
    found.push(average(hues[peak]!));
    for (const near of [peak - 1, peak, peak + 1]) left[(near + HUE_BINS) % HUE_BINS] = 0;
  }
  if (found.length === 0) return null;

  const edge = [...edges.values()].sort((a, b) => b.weight - a.weight)[0];
  const edgeColor = edge && edge.weight >= edgeCount * 0.4 ? average(edge) : WHITE;
  const background = luminance(edgeColor) >= 0.8 ? edgeColor : WHITE;
  const text = darkenFor(darks.weight >= opaque * 0.005 ? average(darks) : DEFAULT_TEXT, [background], TEXT_CONTRAST);

  return paletteFrom(found[0]!, { background, text, found });
}
