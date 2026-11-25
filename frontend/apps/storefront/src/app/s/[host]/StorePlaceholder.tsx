'use client';

import Typography from '@mui/material/Typography';
import { EmptyState, PageContainer } from '@orbe/ui';

export function StorePlaceholder({ host }: { host: string }) {
  return (
    <PageContainer maxWidth="md">
      <Typography variant="h4" component="h1" gutterBottom>
        {host}
      </Typography>
      <EmptyState title="Vitrine em construção" description="O catálogo e o checkout desta loja chegam na fase F4." />
    </PageContainer>
  );
}
