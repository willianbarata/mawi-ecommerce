/** Regras de tela do CRM (F11): cores por classificação/NPS, agrupamento do funil e prévia das mensagens. */

export type Tone = 'neutral' | 'info' | 'warning' | 'success' | 'danger';

export const CLASS_TONE: Record<string, Tone> = { Champion: 'success', Loyal: 'info', New: 'neutral', AtRisk: 'warning', Lost: 'danger' };

export const CATEGORY_TONE: Record<string, Tone> = { Promoter: 'success', Passive: 'neutral', Detractor: 'danger' };

export const DEAL_TONE: Record<string, Tone> = { Open: 'info', Won: 'success', Lost: 'danger' };

export const ACTIVITY_TYPES = ['Task', 'Call', 'Meeting', 'Visit', 'WhatsApp', 'Note', 'Email'] as const;

export const RFM_CLASSES = ['Champion', 'Loyal', 'New', 'AtRisk', 'Lost'] as const;

/** Negócios abertos por etapa, na ordem do funil, com a soma dos valores. */
export function groupByStage<D extends { stageId: string; value: number; status: string }>(deals: D[], stages: { id: string }[]) {
  return stages.map((s) => {
    const list = deals.filter((d) => d.stageId === s.id && d.status === 'Open');
    return { stageId: s.id, deals: list, total: Math.round(list.reduce((sum, d) => sum + d.value, 0) * 100) / 100 };
  });
}

/** Prévia igual ao servidor: {nome} vira o primeiro nome e {cupom} o código. */
export function renderCampaign(message: string, customerName: string, coupon?: string | null): string {
  const first = customerName.trim().split(/\s+/)[0] ?? customerName;
  return message.replace(/\{nome\}/gi, first).replace(/\{cupom\}/gi, (coupon ?? '').toUpperCase());
}

/** Link de conversa no WhatsApp (DDI 55 para números nacionais). */
export function whatsappLink(phone: string | null | undefined, text?: string): string | null {
  const digits = (phone ?? '').replace(/\D/g, '');
  if (digits.length < 10) return null;
  const full = digits.length <= 11 ? `55${digits}` : digits;
  return `https://wa.me/${full}${text ? `?text=${encodeURIComponent(text)}` : ''}`;
}

/** Converte o formulário do segmento (campos vazios = sem filtro) no filtro da API. */
export function toFilter(form: Record<string, string | boolean | string[]>) {
  const num = (k: string) => (typeof form[k] === 'string' && (form[k] as string).trim() !== '' ? Number(form[k]) : null);
  return {
    minOrders: num('minOrders'),
    maxOrders: num('maxOrders'),
    minTotal: num('minTotal'),
    minAvgTicket: num('minAvgTicket'),
    inactiveDays: num('inactiveDays'),
    activeWithinDays: num('activeWithinDays'),
    classes: (form.classes as string[]) ?? [],
    tags: ((form.tags as string) ?? '').split(',').map((t) => t.trim()).filter(Boolean),
    birthdayThisMonth: Boolean(form.birthdayThisMonth),
    consent: (form.consent as string) || null,
  };
}
