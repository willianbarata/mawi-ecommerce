'use client';

import Button, { type ButtonProps } from '@mui/material/Button';
import { useState } from 'react';

export { AddressForm, CpfCnpjField, LoadingSkeleton, PageContainer, PageHeader, PhoneField, StatusChip, StickyActionBar, emptyAddress, type AddressValue } from '@orbe/ui';

/**
 * Confirmação em dois toques para ações irreversíveis (docs/50 §4, item 3): o primeiro toque troca o rótulo,
 * o segundo executa. Evita diálogo extra no celular.
 */
export function ConfirmLikeButton({ label, confirmLabel, onConfirm, color = 'primary' }: { label: string; confirmLabel: string; onConfirm: () => Promise<void> | void; color?: ButtonProps['color'] }) {
  const [armed, setArmed] = useState(false);
  const [busy, setBusy] = useState(false);
  return (
    <Button
      color={color}
      variant={armed ? 'contained' : 'text'}
      disabled={busy}
      onBlur={() => setArmed(false)}
      onClick={async () => {
        if (!armed) {
          setArmed(true);
          return;
        }

        setBusy(true);
        try {
          await onConfirm();
        } finally {
          setBusy(false);
          setArmed(false);
        }
      }}
    >
      {armed ? confirmLabel : label}
    </Button>
  );
}
