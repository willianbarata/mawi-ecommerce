'use client';

import { EmptyState, PageContainer } from '@orbe/ui';

export default function LojaNaoEncontrada() {
  return (
    <PageContainer maxWidth="sm">
      <EmptyState title="Loja não encontrada" description="Confira o endereço digitado. Se você é o lojista, verifique o domínio no painel." />
    </PageContainer>
  );
}
