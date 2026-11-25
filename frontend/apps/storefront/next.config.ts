import type { NextConfig } from 'next';

const config: NextConfig = {
  reactStrictMode: true,
  transpilePackages: ['@orbe/ui', '@orbe/utils', '@orbe/i18n', '@orbe/api-client'],
  poweredByHeader: false,
};

export default config;
