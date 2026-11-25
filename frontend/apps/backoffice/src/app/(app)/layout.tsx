import { redirect } from 'next/navigation';
import type { ReactNode } from 'react';
import { getAccessToken } from '@/lib/session';
import { BackofficeShell } from './BackofficeShell';

/** Área autenticada: sem sessão, vai para /login. */
export default async function AppLayout({ children }: { children: ReactNode }) {
  if (!(await getAccessToken())) {
    redirect('/login');
  }

  return <BackofficeShell>{children}</BackofficeShell>;
}
