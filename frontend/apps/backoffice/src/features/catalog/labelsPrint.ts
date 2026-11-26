/** Mesmos limites do backend (LabelErrors). */
export const MAX_COPIES = 500;

export const LABEL_LAYOUTS: Record<string, { label: string; help: string }> = {
  Thermal40x25: { label: 'Térmica 40 × 25 mm', help: 'Rolo de impressora de etiquetas: nome, código de barras e preço.' },
  Shelf60x40: { label: 'Gôndola 60 × 40 mm', help: 'Preço em destaque, "de/por" quando houver preço anterior.' },
  A4Sheet: { label: 'Folha A4 (3 × 10)', help: 'Etiquetas adesivas tipo Pimaco 6180 em impressora comum.' },
};

export interface LabelLine {
  itemId: string;
  name: string;
  variantId: string | null;
  variantLabel?: string;
  copies: number;
}

export const totalLabels = (lines: Pick<LabelLine, 'copies'>[]): number => lines.reduce((sum, l) => sum + l.copies, 0);
