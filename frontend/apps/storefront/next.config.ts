import type { NextConfig } from 'next';

const api = process.env.MAWI_API_URL ?? 'http://localhost:5080';

const config: NextConfig = {
  reactStrictMode: true,
  transpilePackages: ['@mawi/ui', '@mawi/utils', '@mawi/i18n', '@mawi/api-client'],
  poweredByHeader: false,
  // O navegador fala com a API na mesma origem da loja: sem CORS e com o host da loja em X-Forwarded-Host.
  async rewrites() {
    return [{ source: '/api/v1/:path*', destination: `${api}/api/v1/:path*` }];
  },
};

export default config;
