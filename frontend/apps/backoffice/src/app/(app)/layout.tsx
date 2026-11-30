import { redirect } from 'next/navigation';
import type { ReactNode } from 'react';
import { getAccessToken, getRefreshToken } from '@/lib/session';
import { getTenantBranding } from '@/lib/tenant';
import { BackofficeShell } from './BackofficeShell';

/** Área autenticada: sem sessão, vai para /login. */
export default async function AppLayout({ children }: { children: ReactNode }) {
  // Sem access mas com refresh: a primeira chamada pelo BFF renova a sessão.
  if (!(await getAccessToken()) && !(await getRefreshToken())) {
    redirect('/login');
  }

  const { tenantName, logoUrl, tenantId } = await getTenantBranding();
  return (
    <BackofficeShell tenantName={tenantName} logoUrl={logoUrl} tenantId={tenantId}>
      {children}
    </BackofficeShell>
  );
}
