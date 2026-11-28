'use client';

import Container from '@mui/material/Container';
import Typography from '@mui/material/Typography';
import { formatDate } from '@orbe/utils';

/** Texto da política como parágrafos simples (sem HTML vindo da API). */
export function PolicyView({ title, content, lastUpdated }: { title: string; content: string; lastUpdated: string }) {
  return (
    <Container maxWidth="md" sx={{ py: { xs: 3, md: 5 } }}>
      <Typography variant="h4" component="h1" fontWeight={700} gutterBottom>
        {title}
      </Typography>
      <Typography variant="caption" color="text.secondary" component="p" sx={{ mb: 3 }}>
        {formatDate(lastUpdated)}
      </Typography>
      <Typography component="div" sx={{ whiteSpace: 'pre-line', lineHeight: 1.75 }}>
        {content.replace(/^#+\s*/gm, '')}
      </Typography>
    </Container>
  );
}
