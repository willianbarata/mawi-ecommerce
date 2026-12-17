import { defineConfig } from 'orval';

// Gera tipos, funções e hooks TanStack Query a partir do OpenAPI da API (docs/50 §7).
// Atualizar: exporte openapi.json da API (GET /openapi/v1.json) e rode `pnpm generate`.
export default defineConfig({
  mawi: {
    input: { target: './openapi.json' },
    output: {
      mode: 'tags-split',
      target: './src/generated/endpoints',
      schemas: './src/generated/model',
      client: 'react-query',
      httpClient: 'fetch',
      clean: true,
      override: {
        mutator: { path: './src/http.ts', name: 'mawiFetch' },
        query: { useQuery: true, useMutation: true, signal: true },
      },
    },
  },
});
