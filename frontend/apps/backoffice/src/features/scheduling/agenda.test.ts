import { describe, expect, it } from 'vitest';
import { dayRange, layoutDay, shiftDate } from './agenda';

describe('agenda do dia', () => {
  it('troca de dia sem pular por causa do fuso', () => {
    expect(shiftDate('2026-12-31', 1)).toBe('2027-01-01');
    expect(shiftDate('2026-03-01', -1)).toBe('2026-02-28');
  });

  it('dia vai da meia-noite à meia-noite local', () => {
    const r = dayRange('2026-12-07');
    expect(new Date(r.to).getTime() - new Date(r.from).getTime()).toBe(24 * 3600000);
  });

  it('grade de 8h às 20h, ampliada para caber agendamentos fora dela', () => {
    expect(layoutDay([], '2026-12-07').hours).toEqual([8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19]);
    const early = { startAt: new Date('2026-12-07T07:30:00').toISOString(), endAt: new Date('2026-12-07T08:00:00').toISOString() };
    const layout = layoutDay([early], '2026-12-07');
    expect(layout.hours[0]).toBe(7);
    expect(layout.position(early)).toEqual({ top: 0.5, height: 0.5 });
  });
});
