'use client';

import { EmptyState, OrbeThemeProvider, PageContainer } from '@orbe/ui';

/** Mensagem de página inteira (loja inexistente, em manutenção) com o tema neutro. */
export function StoreMessage({ title, description }: { title: string; description?: string }) {
  return (
    <OrbeThemeProvider>
      <PageContainer maxWidth="sm">
        <EmptyState title={title} description={description} />
      </PageContainer>
    </OrbeThemeProvider>
  );
}
