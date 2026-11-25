'use client';

import Alert from '@mui/material/Alert';
import Stack from '@mui/material/Stack';
import { EmptyState, OfflineBanner, PageContainer, PageHeader } from '@orbe/ui';
import { useEffect, useState } from 'react';
import { PosDatabase } from '@/offline/db';

/** Entrada do PDV. Pareamento do dispositivo, PIN e tela de venda chegam na F7 (docs/33). */
export default function PosHome() {
  const [pending, setPending] = useState(0);

  useEffect(() => {
    const db = new PosDatabase();
    db.pendingSales.count().then(setPending).catch(() => setPending(0));
    return () => db.close();
  }, []);

  return (
    <>
      <OfflineBanner pendingCount={pending} />
      <PageContainer maxWidth="md">
        <PageHeader title="PDV" subtitle="Frente de caixa" />
        <Stack spacing={2}>
          <Alert severity="info">Base offline pronta: catálogo e fila de vendas no IndexedDB, com sincronização idempotente.</Alert>
          <EmptyState title="Dispositivo não pareado" description="O pareamento com código e o login por PIN chegam na fase F7." />
        </Stack>
      </PageContainer>
    </>
  );
}
