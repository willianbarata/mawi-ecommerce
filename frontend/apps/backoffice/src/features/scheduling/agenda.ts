/** Regras de tela da agenda (F9-FE-01), puras e testadas em agenda.test.ts. Datas no fuso do navegador. */

export const localDate = (d: Date): string => new Date(d.getTime() - d.getTimezoneOffset() * 60000).toISOString().slice(0, 10);

export function shiftDate(date: string, days: number): string {
  const d = new Date(`${date}T12:00:00`);
  d.setDate(d.getDate() + days);
  return localDate(d);
}

/** Intervalo [00:00, 24:00) do dia local em ISO (para a consulta da agenda). */
export function dayRange(date: string): { from: string; to: string } {
  const start = new Date(`${date}T00:00:00`);
  const end = new Date(start);
  end.setDate(end.getDate() + 1);
  return { from: start.toISOString(), to: end.toISOString() };
}

interface Timed {
  startAt: string;
  endAt: string;
}

/**
 * Faixa de horas exibida (8h–20h por padrão, ampliada para caber todos os agendamentos) e a posição de cada um,
 * em horas a partir do topo.
 */
export function layoutDay(appointments: Timed[], date: string) {
  const base = new Date(`${date}T00:00:00`).getTime();
  const hourOf = (iso: string) => (new Date(iso).getTime() - base) / 3600000;
  let first = 8;
  let last = 20;
  for (const a of appointments) {
    first = Math.min(first, Math.floor(hourOf(a.startAt)));
    last = Math.max(last, Math.ceil(hourOf(a.endAt)));
  }
  first = Math.max(0, first);
  last = Math.min(24, last);
  return {
    hours: Array.from({ length: last - first }, (_, i) => first + i),
    position: (a: Timed) => ({ top: hourOf(a.startAt) - first, height: hourOf(a.endAt) - hourOf(a.startAt) }),
  };
}
