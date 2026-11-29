import { describe, expect, it } from 'vitest';
import { dayRange, dropTime, layoutDay, layoutDays, monthGrid, shiftDate, shiftMonth, weekDays } from './agenda';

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

describe('semana, mês e arrastar (F9-FE-01)', () => {
  it('semana vai de segunda a domingo', () => {
    expect(weekDays('2026-12-02')).toEqual(['2026-11-30', '2026-12-01', '2026-12-02', '2026-12-03', '2026-12-04', '2026-12-05', '2026-12-06']);
    expect(weekDays('2026-12-06')[0]).toBe('2026-11-30');
  });

  it('mês em semanas completas que cobrem do dia 1 ao último', () => {
    const grid = monthGrid('2026-12-15');
    expect(grid[0]![0]).toBe('2026-11-30');
    expect(grid[grid.length - 1]![6]).toBe('2027-01-03');
    expect(grid.flat()).toContain('2026-12-31');
    // Fevereiro de 2027 começa numa segunda e tem 28 dias: 4 semanas exatas.
    expect(monthGrid('2027-02-10')).toHaveLength(4);
    expect(monthGrid('2026-02-10')).toHaveLength(5);
  });

  it('troca de mês sem estourar o dia 31', () => {
    expect(shiftMonth('2026-01-31', 1)).toBe('2026-02-28');
    expect(shiftMonth('2026-12-15', 1)).toBe('2027-01-15');
    expect(shiftMonth('2026-01-15', -1)).toBe('2025-12-15');
  });

  it('soltar o card vira horário arredondado ao passo da agenda', () => {
    // Grade começa às 8h, 64 px por hora: 2,5 h abaixo do topo = 10:30.
    expect(dropTime('2026-12-07', 8, 160, 64, 10)).toBe(new Date('2026-12-07T10:30:00').toISOString());
    // 10:37 arredonda para 10:40 com passo de 10 min.
    expect(dropTime('2026-12-07', 8, 64 * (2 + 37 / 60), 64, 10)).toBe(new Date('2026-12-07T10:40:00').toISOString());
    expect(dropTime('2026-12-07', 8, -600, 64, 15)).toBe(new Date('2026-12-07T00:00:00').toISOString());
  });

  it('semana usa a mesma faixa de horas em todos os dias', () => {
    const late = { startAt: new Date('2026-12-03T20:00:00').toISOString(), endAt: new Date('2026-12-03T21:00:00').toISOString() };
    const layout = layoutDays([late], weekDays('2026-12-03'));
    expect(layout.hours[0]).toBe(8);
    expect(layout.hours[layout.hours.length - 1]).toBe(20);
    expect(layout.position(late)).toEqual({ top: 12, height: 1 });
  });
});
