'use client';

import Alert from '@mui/material/Alert';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import ButtonBase from '@mui/material/ButtonBase';
import Stack from '@mui/material/Stack';
import Typography from '@mui/material/Typography';
import ColorizeOutlinedIcon from '@mui/icons-material/ColorizeOutlined';
import { paletteFrom, suggestPalette, type SuggestedPalette } from '@mawi/ui';
import { useTranslations } from 'next-intl';
import { useState } from 'react';

/** Lado máximo da cópia analisada: basta para achar as cores e é instantâneo no celular. */
const SAMPLE_SIZE = 160;

async function readPalette(file: File): Promise<SuggestedPalette | null> {
  const url = URL.createObjectURL(file);
  try {
    const image = new Image();
    image.src = url;
    await image.decode();
    const scale = Math.min(1, SAMPLE_SIZE / Math.max(image.naturalWidth, image.naturalHeight));
    const width = Math.max(1, Math.round(image.naturalWidth * scale));
    const height = Math.max(1, Math.round(image.naturalHeight * scale));
    const context = Object.assign(document.createElement('canvas'), { width, height }).getContext('2d');
    if (!context) throw new Error('canvas indisponível');
    context.drawImage(image, 0, 0, width, height);
    return suggestPalette(context.getImageData(0, 0, width, height).data, width, height);
  } finally {
    URL.revokeObjectURL(url);
  }
}

/** Sugere as cores da loja a partir de uma imagem. A imagem é lida no navegador e não é enviada. */
export function ImagePalette({ onApply }: { onApply: (palette: SuggestedPalette) => void }) {
  const t = useTranslations('storeAdmin');
  const [palette, setPalette] = useState<SuggestedPalette | null>(null);
  const [selected, setSelected] = useState<string | null>(null);
  const [failure, setFailure] = useState<'imageNoColors' | 'imageError' | null>(null);

  const pick = async (file: File) => {
    setFailure(null);
    setPalette(null);
    try {
      const next = await readPalette(file);
      if (!next) {
        setFailure('imageNoColors');
        return;
      }
      setPalette(next);
      setSelected(next.found[0] ?? null);
      onApply(next);
    } catch {
      setFailure('imageError');
    }
  };

  const choose = (color: string) => {
    if (!palette) return;
    setSelected(color);
    onApply(paletteFrom(color, palette));
  };

  return (
    <Stack spacing={1} sx={{ alignItems: 'flex-start' }}>
      <Button component="label" variant="outlined" startIcon={<ColorizeOutlinedIcon />}>
        {t('theme.fromImage')}
        <input
          type="file"
          accept="image/*"
          hidden
          onChange={(e) => {
            const file = e.target.files?.[0];
            e.target.value = '';
            if (file) void pick(file);
          }}
        />
      </Button>
      <Typography variant="body2" color="text.secondary">{t('theme.fromImageHint')}</Typography>
      {palette && palette.found.length > 1 && (
        <>
          <Typography variant="body2">{t('theme.foundColors')}</Typography>
          <Stack direction="row" spacing={1} useFlexGap sx={{ flexWrap: 'wrap' }}>
            {palette.found.map((color) => (
              <ButtonBase
                key={color}
                onClick={() => choose(color)}
                aria-label={t('theme.useColor', { color })}
                aria-pressed={selected === color}
                focusRipple
                sx={{ width: 48, height: 48, borderRadius: '50%', border: 3, borderColor: selected === color ? 'text.primary' : 'divider' }}
              >
                <Box sx={{ width: '100%', height: '100%', borderRadius: '50%', bgcolor: color }} />
              </ButtonBase>
            ))}
          </Stack>
        </>
      )}
      {failure && <Alert severity="warning" sx={{ width: '100%' }}>{t(`theme.${failure}`)}</Alert>}
    </Stack>
  );
}
