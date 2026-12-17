import type { Preview } from '@storybook/react-vite';
import { MawiThemeProvider } from '../src/theme/MawiThemeProvider';

const preview: Preview = {
  decorators: [
    (Story, context) => (
      <MawiThemeProvider mode={context.globals.theme === 'dark' ? 'dark' : 'light'}>
        <Story />
      </MawiThemeProvider>
    ),
  ],
  globalTypes: {
    theme: {
      description: 'Tema',
      toolbar: { title: 'Tema', items: ['light', 'dark'], dynamicTitle: true },
    },
  },
  initialGlobals: { theme: 'light' },
  parameters: {
    layout: 'padded',
    // Acessibilidade: violações aparecem como erro no painel (docs/50 §3.4).
    a11y: { test: 'error' },
    viewport: {
      options: {
        mobile: { name: 'Celular 360', styles: { width: '360px', height: '740px' } },
        tablet: { name: 'Tablet', styles: { width: '768px', height: '1024px' } },
      },
    },
  },
};

export default preview;
