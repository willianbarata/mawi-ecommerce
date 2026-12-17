import path from 'node:path';
import type { NextConfig } from 'next';

const config: NextConfig = {
  // Imagem Docker enxuta (ver docs/deploy/easypanel.md). A raiz do monorepo entra no rastreio de arquivos.
  output: 'standalone',
  outputFileTracingRoot: path.join(__dirname, '../..'),
  reactStrictMode: true,
  transpilePackages: ['@mawi/ui', '@mawi/utils', '@mawi/i18n', '@mawi/api-client'],
  poweredByHeader: false,
};

export default config;
