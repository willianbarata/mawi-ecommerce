export const ENTRY_STATUS: Record<string, { label: string; tone: 'info' | 'success' | 'neutral' }> = {
  Draft: { label: 'Rascunho', tone: 'info' },
  Posted: { label: 'Lançada', tone: 'success' },
  Cancelled: { label: 'Cancelada', tone: 'neutral' },
};

export const COUNT_STATUS: Record<string, { label: string; tone: 'info' | 'success' | 'neutral' }> = {
  Open: { label: 'Em contagem', tone: 'info' },
  Approved: { label: 'Aprovado', tone: 'success' },
  Cancelled: { label: 'Cancelado', tone: 'neutral' },
};
