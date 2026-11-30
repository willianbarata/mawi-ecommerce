import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { useState } from 'react';
import { OrbeThemeProvider } from '../../theme/OrbeThemeProvider';
import { applyKey, NumericKeypad, parseKeypad, SupervisorAuthDialog } from './Keypad';

describe('teclado sobre valor sugerido', () => {
  it('a primeira tecla substitui a sugestão', () => {
    let v = applyKey('249,50', '1', true, true);
    expect(v).toBe('1');
    for (const k of ['0', '0']) v = applyKey(v, k, true);
    expect(v).toBe('100');
    expect(applyKey('249,50', 'back', true, true)).toBe('');
    expect(applyKey('249,50', ',', true, true)).toBe('0,');
    expect(applyKey('249,50', '1', true)).toBe('249,50'); // sem substituir, centavos completos bloqueiam
  });
});

describe('NumericKeypad', () => {
  it('monta valores com vírgula e no máximo 2 casas', () => {
    let v = '';
    for (const k of ['5', '0', ',', '7', '5', '9']) v = applyKey(v, k, true);
    expect(v).toBe('50,75');
    expect(parseKeypad(v)).toBe(50.75);
    expect(applyKey('12', ',', false)).toBe('12');
    expect(applyKey('0', '7', true)).toBe('7');
    expect(applyKey('43', 'back', true)).toBe('4');
  });

  it('digita pelo toque', async () => {
    function Harness() {
      const [v, setV] = useState('');
      return (
        <>
          <NumericKeypad value={v} onChange={setV} decimal />
          <output data-testid="v">{v}</output>
        </>
      );
    }
    render(
      <OrbeThemeProvider>
        <Harness />
      </OrbeThemeProvider>,
    );
    await userEvent.click(screen.getByRole('button', { name: '4' }));
    await userEvent.click(screen.getByRole('button', { name: '3' }));
    await userEvent.click(screen.getByRole('button', { name: ',' }));
    await userEvent.click(screen.getByRole('button', { name: '7' }));
    expect(screen.getByTestId('v')).toHaveTextContent('43,7');
  }, 15_000);
});

describe('SupervisorAuthDialog (CA-POS-06)', () => {
  it('envia o PIN e mostra erro quando não autoriza', async () => {
    const pins: string[] = [];
    render(
      <OrbeThemeProvider>
        <SupervisorAuthDialog open reason="Desconto de 25%" onClose={() => undefined} onSubmit={async (pin) => (pins.push(pin), false)} />
      </OrbeThemeProvider>,
    );
    await userEvent.type(screen.getByLabelText('PIN'), '4321{Enter}');
    expect(pins).toEqual(['4321']);
    expect(await screen.findByText('PIN inválido ou sem permissão.')).toBeInTheDocument();
  }, 15_000);
});
