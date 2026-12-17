'use client';

import { EmptyState, MawiThemeProvider, PageContainer } from '@mawi/ui';

/** Mensagem de página inteira (loja inexistente, em manutenção) com o tema neutro. */
export function StoreMessage({ title, description }: { title: string; description?: string }) {
  return (
    <MawiThemeProvider>
      <PageContainer maxWidth="sm">
        <EmptyState title={title} description={description} />
      </PageContainer>
    </MawiThemeProvider>
  );
}
