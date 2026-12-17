import type { NextConfig } from 'next';

const config: NextConfig = {
  reactStrictMode: true,
  transpilePackages: ['@mawi/ui', '@mawi/utils', '@mawi/i18n', '@mawi/api-client'],
  poweredByHeader: false,
};

export default config;
