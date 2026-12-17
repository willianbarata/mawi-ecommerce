'use client';

import Alert from '@mui/material/Alert';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import IconButton from '@mui/material/IconButton';
import Stack from '@mui/material/Stack';
import TextField from '@mui/material/TextField';
import QrCodeScannerIcon from '@mui/icons-material/QrCodeScanner';
import { ptBR } from '@mawi/i18n';
import { useEffect, useRef, useState } from 'react';
import { ResponsiveDialog } from '../layout/Page';

/** Formatos usados no varejo brasileiro (EAN-13/8 nos produtos, Code 128 em etiquetas internas, QR). */
export const BARCODE_FORMATS = ['ean_13', 'ean_8', 'upc_a', 'upc_e', 'code_128', 'code_39', 'itf', 'qr_code'] as const;

interface DetectedBarcode {
  rawValue: string;
}

interface BarcodeDetectorLike {
  detect(source: CanvasImageSource): Promise<DetectedBarcode[]>;
}

type BarcodeDetectorCtor = new (options?: { formats?: readonly string[] }) => BarcodeDetectorLike;

/** API nativa (Chrome/Android, Edge). Sem ela o leitor cai para digitação/leitor USB. */
export function getBarcodeDetector(): BarcodeDetectorCtor | null {
  if (typeof window === 'undefined') return null;
  return ((window as unknown as { BarcodeDetector?: BarcodeDetectorCtor }).BarcodeDetector) ?? null;
}

export interface BarcodeScannerDialogProps {
  open: boolean;
  onClose: () => void;
  onDetected: (code: string) => void;
}

/**
 * Leitor de código de barras pela câmera traseira (docs/50: PDV, inventário e recebimento no celular).
 * Usa `BarcodeDetector` nativo; quando indisponível ou sem permissão, oferece digitar o código.
 */
export function BarcodeScannerDialog({ open, onClose, onDetected }: BarcodeScannerDialogProps) {
  const videoRef = useRef<HTMLVideoElement>(null);
  const [status, setStatus] = useState<'starting' | 'scanning' | 'unsupported' | 'denied'>('starting');
  const [manual, setManual] = useState('');
  const detected = useRef(onDetected);
  detected.current = onDetected;

  useEffect(() => {
    if (!open) return;
    const Detector = getBarcodeDetector();
    if (!Detector || !navigator.mediaDevices?.getUserMedia) {
      setStatus('unsupported');
      return;
    }

    let stream: MediaStream | null = null;
    let frame = 0;
    let stopped = false;
    const detector = new Detector({ formats: BARCODE_FORMATS });

    const tick = async () => {
      if (stopped || !videoRef.current) return;
      try {
        if (videoRef.current.readyState >= 2) {
          const codes = await detector.detect(videoRef.current);
          const code = codes.find((c) => c.rawValue)?.rawValue;
          if (code) {
            navigator.vibrate?.(60);
            detected.current(code);
            return;
          }
        }
      } catch {
        // quadro ilegível: tenta o próximo
      }

      frame = requestAnimationFrame(tick);
    };

    setStatus('starting');
    navigator.mediaDevices
      .getUserMedia({ video: { facingMode: { ideal: 'environment' } }, audio: false })
      .then(async (s) => {
        stream = s;
        if (stopped || !videoRef.current) return;
        videoRef.current.srcObject = s;
        await videoRef.current.play().catch(() => undefined);
        setStatus('scanning');
        frame = requestAnimationFrame(tick);
      })
      .catch(() => setStatus('denied'));

    return () => {
      stopped = true;
      cancelAnimationFrame(frame);
      stream?.getTracks().forEach((t) => t.stop());
    };
  }, [open]);

  const submitManual = () => {
    const code = manual.trim();
    if (!code) return;
    setManual('');
    onDetected(code);
  };

  return (
    <ResponsiveDialog open={open} title={ptBR.scanner.title} onClose={onClose} actions={<Button onClick={onClose}>{ptBR.common.cancel}</Button>}>
      <Stack spacing={2} sx={{ pt: 1 }}>
        {(status === 'starting' || status === 'scanning') && (
          <Box sx={{ position: 'relative', borderRadius: 2, overflow: 'hidden', bgcolor: 'common.black', aspectRatio: '4 / 3' }}>
            <video ref={videoRef} muted playsInline style={{ width: '100%', height: '100%', objectFit: 'cover' }} />
            <Box sx={{ position: 'absolute', left: '10%', right: '10%', top: '45%', height: 2, bgcolor: 'error.main', opacity: 0.8 }} />
          </Box>
        )}
        {status === 'unsupported' && <Alert severity="info">{ptBR.scanner.unsupported}</Alert>}
        {status === 'denied' && <Alert severity="warning">{ptBR.scanner.denied}</Alert>}
        <Stack direction="row" spacing={1}>
          <TextField
            label={ptBR.scanner.manual}
            value={manual}
            onChange={(e) => setManual(e.target.value)}
            onKeyDown={(e) => e.key === 'Enter' && submitManual()}
            slotProps={{ htmlInput: { inputMode: 'numeric' } }}
          />
          <Button variant="outlined" onClick={submitManual} disabled={!manual.trim()}>{ptBR.scanner.use}</Button>
        </Stack>
      </Stack>
    </ResponsiveDialog>
  );
}

/** Botão de ícone que abre o leitor e devolve o código lido. */
export function BarcodeScanButton({ onDetected }: { onDetected: (code: string) => void }) {
  const [open, setOpen] = useState(false);
  return (
    <>
      <IconButton aria-label={ptBR.scanner.open} onClick={() => setOpen(true)}>
        <QrCodeScannerIcon />
      </IconButton>
      <BarcodeScannerDialog
        open={open}
        onClose={() => setOpen(false)}
        onDetected={(code) => {
          setOpen(false);
          onDetected(code);
        }}
      />
    </>
  );
}
