'use client';

import ExpandMoreIcon from '@mui/icons-material/ExpandMore';
import WhatsAppIcon from '@mui/icons-material/WhatsApp';
import Accordion from '@mui/material/Accordion';
import AccordionDetails from '@mui/material/AccordionDetails';
import AccordionSummary from '@mui/material/AccordionSummary';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Card from '@mui/material/Card';
import CardActionArea from '@mui/material/CardActionArea';
import Container from '@mui/material/Container';
import Link from '@mui/material/Link';
import Stack from '@mui/material/Stack';
import Typography from '@mui/material/Typography';
import type { PublicCategoryDto, PublicProductCardDto, StorefrontBannerDto, StorefrontBlockDto } from '@orbe/api-client';
import NextLink from 'next/link';
import { useEffect, useState } from 'react';
import { t } from '@/lib/i18n';
import { parseSettings, whatsappLink } from '@/lib/theme';
import { ProductGrid } from './ProductGrid';

export interface BlockData {
  banners: StorefrontBannerDto[];
  categories: PublicCategoryDto[];
  /** Produtos por bloco (id do bloco → cards), carregados no servidor. */
  products: Record<string, PublicProductCardDto[]>;
  whatsAppNumber?: string | null;
}

/** Renderiza os blocos da página na ordem definida no editor (F4-FE-01). Tipos desconhecidos são ignorados. */
export function Blocks({ blocks, data }: { blocks: StorefrontBlockDto[]; data: BlockData }) {
  return (
    <>
      {blocks
        .filter((b) => b.isVisible)
        .sort((a, b) => a.sortOrder - b.sortOrder)
        .map((block) => (
          <Block key={block.id} block={block} data={data} />
        ))}
    </>
  );
}

function Section({ title, subtitle, action, children }: { title?: string | null; subtitle?: string | null; action?: { href: string; label: string }; children: React.ReactNode }) {
  return (
    <Container maxWidth="lg" component="section" sx={{ py: { xs: 3, md: 5 } }}>
      {(title || action) && (
        <Stack direction="row" alignItems="baseline" justifyContent="space-between" sx={{ mb: 2 }}>
          <Box>
            {title && (
              <Typography variant="h5" component="h2" fontWeight={700}>
                {title}
              </Typography>
            )}
            {subtitle && <Typography color="text.secondary">{subtitle}</Typography>}
          </Box>
          {action && (
            <Link component={NextLink} href={action.href} fontWeight={600}>
              {action.label}
            </Link>
          )}
        </Stack>
      )}
      {children}
    </Container>
  );
}

function Block({ block, data }: { block: StorefrontBlockDto; data: BlockData }) {
  const settings = parseSettings(block.settingsJson);
  switch (block.type) {
    case 'BannerCarousel':
      return <BannerCarousel banners={data.banners.filter((b) => b.position === 'Hero')} />;
    case 'FeaturedProducts':
    case 'ProductGrid':
      return (
        <Section title={block.title ?? t('store.featured')} subtitle={block.subtitle} action={{ href: '/busca', label: t('store.seeAll') }}>
          <ProductGrid products={data.products[block.id] ?? []} />
        </Section>
      );
    case 'CategoryShowcase':
      return data.categories.length === 0 ? null : (
        <Section title={block.title ?? t('store.categories')} subtitle={block.subtitle}>
          <Box sx={{ display: 'grid', gap: 1.5, gridTemplateColumns: { xs: 'repeat(2, 1fr)', md: 'repeat(4, 1fr)' } }}>
            {data.categories.map((c) => (
              <Card key={c.id} variant="outlined">
                <CardActionArea component={NextLink} href={`/c/${c.slug}`} sx={{ p: 2.5, textAlign: 'center' }}>
                  <Typography fontWeight={700}>{c.name}</Typography>
                  <Typography variant="caption" color="text.secondary">
                    {c.products}
                  </Typography>
                </CardActionArea>
              </Card>
            ))}
          </Box>
        </Section>
      );
    case 'Text':
      return (
        <Section title={block.title} subtitle={block.subtitle}>
          {typeof settings.text === 'string' && <Typography sx={{ whiteSpace: 'pre-line', maxWidth: 760 }}>{settings.text}</Typography>}
        </Section>
      );
    case 'Image':
      return typeof settings.imageUrl === 'string' ? (
        <Section title={block.title} subtitle={block.subtitle}>
          <Box component="img" src={settings.imageUrl} alt={block.title ?? ''} sx={{ width: '100%', borderRadius: 2 }} />
        </Section>
      ) : null;
    case 'Faq': {
      const items = Array.isArray(settings.items) ? (settings.items as { question?: string; answer?: string }[]) : [];
      return (
        <Section title={block.title} subtitle={block.subtitle}>
          {items
            .filter((i) => i.question && i.answer)
            .map((i) => (
              <Accordion key={i.question} disableGutters variant="outlined">
                <AccordionSummary expandIcon={<ExpandMoreIcon />}>
                  <Typography fontWeight={600}>{i.question}</Typography>
                </AccordionSummary>
                <AccordionDetails>
                  <Typography color="text.secondary">{i.answer}</Typography>
                </AccordionDetails>
              </Accordion>
            ))}
        </Section>
      );
    }
    case 'WhatsAppCta':
      return data.whatsAppNumber ? (
        <Section>
          <Card sx={{ p: { xs: 3, md: 4 }, bgcolor: 'primary.main', color: 'primary.contrastText', textAlign: 'center' }}>
            <Typography variant="h5" component="h2" fontWeight={700} gutterBottom>
              {block.title ?? t('store.whatsappCta')}
            </Typography>
            {block.subtitle && <Typography sx={{ mb: 2, opacity: 0.9 }}>{block.subtitle}</Typography>}
            <Button variant="contained" color="success" size="large" startIcon={<WhatsAppIcon />} href={whatsappLink(data.whatsAppNumber)} target="_blank" rel="noopener">
              {t('store.whatsappCta')}
            </Button>
          </Card>
        </Section>
      ) : null;
    default:
      return null;
  }
}

function BannerCarousel({ banners }: { banners: StorefrontBannerDto[] }) {
  const [index, setIndex] = useState(0);
  const sorted = [...banners].sort((a, b) => a.sortOrder - b.sortOrder);

  useEffect(() => {
    if (sorted.length < 2) return;
    const timer = setInterval(() => setIndex((i) => (i + 1) % sorted.length), 6000);
    return () => clearInterval(timer);
  }, [sorted.length]);

  const banner = sorted[index];
  if (!banner) return null;

  return (
    <Box component="section" sx={{ position: 'relative', overflow: 'hidden', bgcolor: 'primary.dark', color: 'common.white' }}>
      <Box
        component="picture"
        sx={{ position: 'absolute', inset: 0, '& img': { width: '100%', height: '100%', objectFit: 'cover', opacity: 0.55 } }}
      >
        {banner.mobileImageUrl && <source media="(max-width: 600px)" srcSet={banner.mobileImageUrl} />}
        <img src={banner.imageUrl} alt="" />
      </Box>
      <Container maxWidth="lg" sx={{ position: 'relative', py: { xs: 7, md: 12 } }}>
        <Typography variant="h3" component="h1" fontWeight={800} sx={{ maxWidth: 640, textShadow: '0 2px 12px rgba(0,0,0,.35)' }}>
          {banner.title}
        </Typography>
        {banner.subtitle && (
          <Typography variant="h6" sx={{ mt: 1, maxWidth: 560, textShadow: '0 1px 8px rgba(0,0,0,.35)' }}>
            {banner.subtitle}
          </Typography>
        )}
        {banner.linkUrl && banner.buttonText && (
          <Button component={NextLink} href={banner.linkUrl} variant="contained" color="secondary" size="large" sx={{ mt: 3 }}>
            {banner.buttonText}
          </Button>
        )}
        {sorted.length > 1 && (
          <Stack direction="row" spacing={1} sx={{ mt: 4 }}>
            {sorted.map((b, i) => (
              <Box
                key={b.id}
                component="button"
                aria-label={`${i + 1}`}
                onClick={() => setIndex(i)}
                sx={{ width: i === index ? 28 : 10, height: 10, borderRadius: 5, border: 0, cursor: 'pointer', bgcolor: i === index ? 'common.white' : 'rgba(255,255,255,.5)', transition: 'width .2s' }}
              />
            ))}
          </Stack>
        )}
      </Container>
    </Box>
  );
}
