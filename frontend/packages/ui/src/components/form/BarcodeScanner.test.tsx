import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { ptBR } from '@mawi/i18n';
import { MawiThemeProvider } from '../../theme/MawiThemeProvider';
import { BarcodeScannerDialog } from './BarcodeScanner';

const wrap = (ui: React.ReactNode) => render(<MawiThemeProvider>{ui}</MawiThemeProvider>);

beforeAll(() => {
  window.matchMedia = (query: string) =>
    ({ matches: false, media: query, onchange: null, addListener: () => {}, removeListener: () => {}, addEventListener: () => {}, removeEventListener: () => {}, dispatchEvent: () => false }) as MediaQueryList;
});

afterEach(() => {
  delete (window as unknown as { BarcodeDetector?: unknown }).BarcodeDetector;
});

describe('BarcodeScannerDialog', () => {
  it('sem suporte no navegador, avisa e aceita o código digitado', async () => {
    const onDetected = vi.fn();
    wrap(<BarcodeScannerDialog open onClose={() => {}} onDetected={onDetected} />);
    expect(screen.getByText(ptBR.scanner.unsupported)).toBeInTheDocument();
    await userEvent.type(screen.getByLabelText(ptBR.scanner.manual), '7891234567895{Enter}');
    expect(onDetected).toHaveBeenCalledWith('7891234567895');
  }, 15_000); // digita com userEvent: lento em máquina carregada

  it('lê o código pela câmera com o BarcodeDetector nativo', async () => {
    const stop = vi.fn();
    Object.defineProperty(navigator, 'mediaDevices', {
      configurable: true,
      value: { getUserMedia: vi.fn().mockResolvedValue({ getTracks: () => [{ stop }] }) },
    });
    Object.defineProperty(HTMLMediaElement.prototype, 'readyState', { configurable: true, get: () => 4 });
    HTMLMediaElement.prototype.play = vi.fn().mockResolvedValue(undefined);
    (window as unknown as { BarcodeDetector: unknown }).BarcodeDetector = class {
      detect = vi.fn().mockResolvedValue([{ rawValue: '7894900011517' }]);
    };

    const onDetected = vi.fn();
    const { unmount } = wrap(<BarcodeScannerDialog open onClose={() => {}} onDetected={onDetected} />);
    await waitFor(() => expect(onDetected).toHaveBeenCalledWith('7894900011517'));
    unmount();
    expect(stop).toHaveBeenCalled();
  });
});
