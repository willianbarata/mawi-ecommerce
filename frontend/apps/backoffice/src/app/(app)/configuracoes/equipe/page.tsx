'use client';

import Alert from '@mui/material/Alert';
import Button from '@mui/material/Button';
import Checkbox from '@mui/material/Checkbox';
import FormControlLabel from '@mui/material/FormControlLabel';
import FormGroup from '@mui/material/FormGroup';
import Snackbar from '@mui/material/Snackbar';
import Stack from '@mui/material/Stack';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import PersonAddAlt1Icon from '@mui/icons-material/PersonAddAlt1';
import {
  ApiError,
  activateMember,
  addMember,
  getListMembersQueryKey,
  okData,
  suspendMember,
  updateMember,
  useListMembers,
  useListRoles,
  type MemberDto,
  type RoleDto,
} from '@orbe/api-client';
import { PageContainer, PageHeader, PhoneField, ResponsiveDialog, ResponsiveList, StatusChip } from '@orbe/ui';
import { formatDateTime, formatPhone } from '@orbe/utils';
import { useQueryClient } from '@tanstack/react-query';
import { useRouter } from 'next/navigation';
import { useState } from 'react';

/** Equipe e papéis (docs/20 §20.2). */
export default function EquipePage() {
  const router = useRouter();
  const queryClient = useQueryClient();
  const members = useListMembers();
  const roles = okData(useListRoles().data) ?? [];
  const [editing, setEditing] = useState<MemberDto | 'new' | null>(null);
  const [toast, setToast] = useState<string | null>(null);
  const roleName = (id: string) => roles.find((r) => r.id === id)?.name ?? '—';

  const refresh = () => queryClient.invalidateQueries({ queryKey: getListMembersQueryKey() });

  return (
    <PageContainer>
      <PageHeader
        title="Equipe"
        subtitle="Quem acessa o sistema e o que pode fazer"
        onBack={() => router.push('/configuracoes')}
        actions={<Button variant="contained" startIcon={<PersonAddAlt1Icon />} onClick={() => setEditing('new')}>Adicionar</Button>}
      />
      <ResponsiveList
        rows={okData(members.data) ?? []}
        getRowId={(m) => m.id}
        loading={members.isLoading}
        error={members.isError}
        onRetry={() => members.refetch()}
        onRowClick={(m) => setEditing(m)}
        columns={[
          { field: 'name', headerName: 'Nome', flex: 2, mobile: 'title' },
          { field: 'email', headerName: 'Login', flex: 2, mobile: 'subtitle', render: (m) => m.email ?? (m.phone ? formatPhone(m.phone) : '—') },
          {
            field: 'roleIds',
            headerName: 'Papéis',
            flex: 2,
            mobile: 'meta',
            render: (m) => (m.isOwner ? <StatusChip label="Proprietário" tone="info" /> : m.roleIds.map(roleName).join(', ')),
          },
          { field: 'lastLoginAt', headerName: 'Último acesso', flex: 1, mobile: 'hidden', render: (m) => (m.lastLoginAt ? formatDateTime(m.lastLoginAt) : 'Nunca') },
          {
            field: 'status',
            headerName: 'Situação',
            flex: 1,
            mobile: 'trailing',
            render: (m) => <StatusChip label={m.status === 'Active' ? 'Ativo' : 'Suspenso'} tone={m.status === 'Active' ? 'success' : 'neutral'} />,
          },
        ]}
      />

      {editing && (
        <MemberDialog
          member={editing === 'new' ? undefined : editing}
          roles={roles}
          onClose={() => setEditing(null)}
          onSaved={async (message) => {
            setEditing(null);
            setToast(message);
            await refresh();
          }}
        />
      )}
      <Snackbar open={!!toast} autoHideDuration={3000} onClose={() => setToast(null)} message={toast} />
    </PageContainer>
  );
}

function MemberDialog({ member, roles, onClose, onSaved }: { member?: MemberDto; roles: RoleDto[]; onClose: () => void; onSaved: (message: string) => void }) {
  const [name, setName] = useState(member?.name ?? '');
  const [email, setEmail] = useState(member?.email ?? '');
  const [phone, setPhone] = useState('');
  const [password, setPassword] = useState('');
  const [roleIds, setRoleIds] = useState<string[]>(member?.roleIds ?? []);
  const [error, setError] = useState<string | null>(null);
  const assignable = roles.filter((r) => r.systemCode !== 'owner');

  const toggle = (id: string) => setRoleIds((all) => (all.includes(id) ? all.filter((x) => x !== id) : [...all, id]));

  const save = async () => {
    setError(null);
    try {
      if (member) {
        await updateMember(member.id, { roleIds, establishmentIds: member.establishmentIds });
        onSaved('Permissões atualizadas.');
      } else {
        await addMember({ name, email: email || null, phone: phone || null, password, roleIds });
        onSaved('Pessoa adicionada à equipe.');
      }
    } catch (e) {
      setError(e instanceof ApiError ? Object.values(e.fieldErrors)[0] ?? e.message : 'Não foi possível salvar.');
    }
  };

  const toggleStatus = async () => {
    if (!member) return;
    try {
      if (member.status === 'Active') await suspendMember(member.id);
      else await activateMember(member.id);
      onSaved(member.status === 'Active' ? 'Acesso suspenso.' : 'Acesso reativado.');
    } catch (e) {
      setError(e instanceof ApiError ? e.message : 'Não foi possível alterar.');
    }
  };

  return (
    <ResponsiveDialog
      open
      title={member ? member.name : 'Adicionar pessoa'}
      onClose={onClose}
      actions={
        <>
          {member && !member.isOwner && (
            <Button color={member.status === 'Active' ? 'error' : 'primary'} onClick={toggleStatus} sx={{ mr: 'auto' }}>
              {member.status === 'Active' ? 'Suspender acesso' : 'Reativar'}
            </Button>
          )}
          <Button onClick={onClose}>Cancelar</Button>
          <Button variant="contained" onClick={save} disabled={!member && (!name || (!email && !phone) || roleIds.length === 0)}>Salvar</Button>
        </>
      }
    >
      <Stack spacing={2} sx={{ pt: 1 }}>
        {error && <Alert severity="error">{error}</Alert>}
        {!member && (
          <>
            <TextField label="Nome" value={name} onChange={(e) => setName(e.target.value)} required autoFocus />
            <TextField label="E-mail" type="email" value={email} onChange={(e) => setEmail(e.target.value)} />
            <PhoneField value={phone} onChange={setPhone} />
            <TextField
              label="Senha inicial"
              type="password"
              value={password}
              onChange={(e) => setPassword(e.target.value)}
              helperText="Se a pessoa já tiver conta na plataforma, ela usa a senha dela."
            />
          </>
        )}
        {member?.isOwner ? (
          <Alert severity="info">Proprietários têm acesso total.</Alert>
        ) : (
          <>
            <Typography variant="subtitle2">Papéis</Typography>
            <FormGroup>
              {assignable.map((r) => (
                <FormControlLabel key={r.id} control={<Checkbox checked={roleIds.includes(r.id)} onChange={() => toggle(r.id)} />} label={r.name} />
              ))}
            </FormGroup>
          </>
        )}
      </Stack>
    </ResponsiveDialog>
  );
}
