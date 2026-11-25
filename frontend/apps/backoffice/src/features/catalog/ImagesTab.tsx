'use client';

import Alert from '@mui/material/Alert';
import Button from '@mui/material/Button';
import LinearProgress from '@mui/material/LinearProgress';
import Stack from '@mui/material/Stack';
import Typography from '@mui/material/Typography';
import { ApiError, okData, uploadFile } from '@orbe/api-client';
import { ImageUploader } from '@orbe/ui';
import { useState } from 'react';

export interface FormImage {
  ref: string;
  url: string;
}

const MAX_IMAGES = 10;

/**
 * Fotos do item: envia pela galeria ou câmera, o servidor gera as versões WebP (RN-CAT-05).
 * A primeira foto é a capa (lista, PDV, loja). As mudanças entram ao salvar o item.
 */
export function ImagesTab({ images, onChange }: { images: FormImage[]; onChange: (images: FormImage[]) => void }) {
  const [uploading, setUploading] = useState(0);
  const [error, setError] = useState<string | null>(null);

  const add = async (files: File[]) => {
    setError(null);
    const room = MAX_IMAGES - images.length;
    const batch = files.slice(0, room);
    setUploading(batch.length);
    const added: FormImage[] = [];
    for (const file of batch) {
      try {
        const result = okData(await uploadFile({ file }, { purpose: 'catalog_image' }));
        const preview = result?.variants.find((v) => v.name === 'medium')?.url ?? result?.url;
        if (result && preview) added.push({ ref: result.id, url: preview });
      } catch (e) {
        setError(e instanceof ApiError ? e.message : `Não foi possível enviar ${file.name}.`);
      } finally {
        setUploading((n) => n - 1);
      }
    }

    onChange([...images, ...added]);
  };

  const makeCover = (ref: string) => {
    const chosen = images.find((i) => i.ref === ref);
    if (chosen) onChange([chosen, ...images.filter((i) => i.ref !== ref)]);
  };

  return (
    <Stack spacing={2}>
      <Typography variant="body2" color="text.secondary">Até {MAX_IMAGES} fotos (JPG, PNG, WebP). A primeira é a capa. Salve o item para aplicar.</Typography>
      {uploading > 0 && <LinearProgress aria-label="Enviando fotos" />}
      <ImageUploader
        images={images.map((i) => ({ id: i.ref, url: i.url }))}
        onAdd={add}
        onRemove={(ref) => onChange(images.filter((i) => i.ref !== ref))}
        max={MAX_IMAGES}
      />
      {images.length > 1 && (
        <Stack direction="row" spacing={1} sx={{ flexWrap: 'wrap', gap: 1 }}>
          {images.slice(1).map((img, i) => (
            <Button key={img.ref} size="small" onClick={() => makeCover(img.ref)}>Usar foto {i + 2} como capa</Button>
          ))}
        </Stack>
      )}
      {error && <Alert severity="error">{error}</Alert>}
    </Stack>
  );
}
