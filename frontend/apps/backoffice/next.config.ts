import path from 'node:path';
import type { NextConfig } from 'next';
import createNextIntlPlugin from 'next-intl/plugin';

const withNextIntl = createNextIntlPlugin('./src/i18n/request.ts');

const config: NextConfig = {
  // Imagem Docker enxuta (ver docs/deploy/easypanel.md). A raiz do monorepo entra no rastreio de arquivos.
  output: 'standalone',
  outputFileTracingRoot: path.join(__dirname, '../..'),
  reactStrictMode: true,
  // Pacotes do monorepo são TypeScript puro (sem build): o Next transpila.
  transpilePackages: ['@mawi/ui', '@mawi/utils', '@mawi/i18n', '@mawi/api-client'],
  poweredByHeader: false,
  // Logo enviado: mesmo endereço da loja, mas aqui a empresa vem da sessão (BFF).
  async rewrites() {
    return [{ source: '/api/v1/public/files/:id', destination: '/api/bff/api/v1/public/files/:id' }];
  },
  async headers() {
    return [
      {
        source: '/:path*',
        headers: [
          { key: 'X-Content-Type-Options', value: 'nosniff' },
          { key: 'Referrer-Policy', value: 'strict-origin-when-cross-origin' },
          { key: 'X-Frame-Options', value: 'DENY' },
        ],
      },
    ];
  },
};

export default withNextIntl(config);
