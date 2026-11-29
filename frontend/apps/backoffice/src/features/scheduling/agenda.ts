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

/** Mesmo dia do mês N meses depois (dia 31 cai no último dia do mês de destino). */
export function shiftMonth(date: string, months: number): string {
  const [y, m, d] = date.split('-').map(Number) as [number, number, number];
  const last = new Date(y, m - 1 + months + 1, 0).getDate();
  return localDate(new Date(y, m - 1 + months, Math.min(d, last), 12));
}

/** Segunda a domingo da semana que contém a data. */
export function weekDays(date: string): string[] {
  const offset = (new Date(`${date}T12:00:00`).getDay() + 6) % 7;
  return Array.from({ length: 7 }, (_, i) => shiftDate(date, i - offset));
}

/** Semanas completas (segunda a domingo) que cobrem o mês da data. */
export function monthGrid(date: string): string[][] {
  const month = date.slice(0, 7);
  const weeks: string[][] = [];
  let monday = weekDays(`${month}-01`)[0]!;
  do {
    const start = monday;
    weeks.push(Array.from({ length: 7 }, (_, i) => shiftDate(start, i)));
    monday = shiftDate(monday, 7);
  } while (monday.slice(0, 7) === month);
  return weeks;
}

/** Intervalo [início do primeiro dia, fim do último) para a consulta da agenda. */
export function spanRange(days: string[]): { from: string; to: string } {
  return { from: dayRange(days[0]!).from, to: dayRange(days[days.length - 1]!).to };
}

/** Faixa de horas comum a vários dias (semana) e a posição de cada agendamento no seu dia. */
export function layoutDays(appointments: Timed[], days: string[]) {
  const layouts = days.map((d) => layoutDay(appointments.filter((a) => localDate(new Date(a.startAt)) === d), d));
  const first = Math.min(...layouts.map((l) => l.hours[0] ?? 8));
  const last = Math.max(...layouts.map((l) => (l.hours[l.hours.length - 1] ?? 19) + 1));
  return {
    hours: Array.from({ length: last - first }, (_, i) => first + i),
    position: (a: Timed) => {
      const base = new Date(`${localDate(new Date(a.startAt))}T00:00:00`).getTime();
      const hourOf = (iso: string) => (new Date(iso).getTime() - base) / 3600000;
      return { top: hourOf(a.startAt) - first, height: hourOf(a.endAt) - hourOf(a.startAt) };
    },
  };
}

/** Horário (ISO) de onde o card foi solto: deslocamento em px na coluna → minutos, arredondado ao passo da agenda. */
export function dropTime(date: string, firstHour: number, offsetPx: number, hourPx: number, stepMinutes: number): string {
  const raw = firstHour * 60 + (offsetPx / hourPx) * 60;
  const snapped = Math.min(24 * 60 - stepMinutes, Math.max(0, Math.round(raw / stepMinutes) * stepMinutes));
  return new Date(new Date(`${date}T00:00:00`).getTime() + snapped * 60000).toISOString();
}
