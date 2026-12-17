import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { useState } from 'react';
import { MawiThemeProvider } from '../theme/MawiThemeProvider';
import { ResponsiveList, StatusChip } from './data/DataDisplay';
import { EmptyState, ErrorState } from './feedback/States';
import { CpfCnpjField, MoneyField, PhoneField } from './form/Fields';

const wrap = (ui: React.ReactNode) => render(<MawiThemeProvider>{ui}</MawiThemeProvider>);

function setViewport(width: number) {
  window.matchMedia = (query: string) => {
    const min = /min-width:\s*(\d+)/.exec(query);
    const max = /max-width:\s*([\d.]+)/.exec(query);
    const matches = (min ? width >= Number(min[1]) : true) && (max ? width <= Number(max[1]) : true);
    return { matches, media: query, onchange: null, addListener: () => {}, removeListener: () => {}, addEventListener: () => {}, removeEventListener: () => {}, dispatchEvent: () => false } as MediaQueryList;
  };
}

describe('MoneyField', () => {
  it('digita da direita para a esquerda como maquininha', async () => {
    function Harness() {
      const [v, setV] = useState<number | null>(0);
      return (
        <>
          <MoneyField label="Preço" value={v} onChange={setV} />
          <output data-testid="value">{v}</output>
        </>
      );
    }
    wrap(<Harness />);
    const input = screen.getByLabelText('Preço');
    await userEvent.click(input);
    await userEvent.keyboard('1234');
    expect(screen.getByTestId('value')).toHaveTextContent('12.34');
    expect(input).toHaveValue('R$ 12,34');
    expect(input).toHaveAttribute('inputmode', 'numeric');
  });
});

describe('CpfCnpjField e PhoneField', () => {
  it('aplica máscara e valida ao sair do campo', async () => {
    function Harness() {
      const [v, setV] = useState('');
      return <CpfCnpjField value={v} onChange={setV} />;
    }
    wrap(<Harness />);
    const input = screen.getByLabelText('CPF/CNPJ');
    await userEvent.type(input, '52998224724');
    expect(input).toHaveValue('529.982.247-24');
    await userEvent.tab();
    expect(screen.getByText('CPF ou CNPJ inválido.')).toBeInTheDocument();
  });

  it('telefone com máscara e teclado de telefone', async () => {
    function Harness() {
      const [v, setV] = useState('');
      return <PhoneField value={v} onChange={setV} />;
    }
    wrap(<Harness />);
    const input = screen.getByLabelText('Celular (WhatsApp)');
    await userEvent.type(input, '11987654321');
    expect(input).toHaveValue('(11) 98765-4321');
    expect(input).toHaveAttribute('inputmode', 'tel');
  });
});

describe('estados', () => {
  it('estado vazio com ação e erro com tentar de novo', async () => {
    const retry = vi.fn();
    wrap(
      <>
        <EmptyState title="Nenhum produto" action={<button>Cadastrar</button>} />
        <ErrorState onRetry={retry} />
      </>,
    );
    expect(screen.getByText('Nenhum produto')).toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: 'Tentar de novo' }));
    expect(retry).toHaveBeenCalledOnce();
  });

  it('chip de status', () => {
    wrap(<StatusChip label="Pago" tone="success" />);
    expect(screen.getByText('Pago')).toBeInTheDocument();
  });
});

describe('ResponsiveList', () => {
  const rows = [
    { id: '1', name: 'Pizza Calabresa', price: 'R$ 49,90' },
    { id: '2', name: 'Refrigerante 2L', price: 'R$ 14,00' },
  ];
  const columns = [
    { field: 'name', headerName: 'Nome', mobile: 'title' as const },
    { field: 'price', headerName: 'Preço', mobile: 'trailing' as const },
  ];

  it('no celular mostra cards tocáveis', async () => {
    setViewport(375);
    const click = vi.fn();
    wrap(<ResponsiveList rows={rows} columns={columns} getRowId={(r) => r.id} onRowClick={click} />);
    expect(screen.getAllByRole('listitem')).toHaveLength(2);
    await userEvent.click(screen.getByText('Pizza Calabresa'));
    expect(click).toHaveBeenCalledWith(rows[0]);
  });

  it('lista vazia mostra estado vazio', () => {
    setViewport(375);
    wrap(<ResponsiveList rows={[]} columns={columns} getRowId={(r: { id: string }) => r.id} />);
    expect(screen.getByText('Nada por aqui ainda')).toBeInTheDocument();
  });
});
