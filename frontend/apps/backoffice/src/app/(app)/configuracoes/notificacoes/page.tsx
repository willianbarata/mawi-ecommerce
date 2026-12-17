'use client';

import Alert from '@mui/material/Alert';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Card from '@mui/material/Card';
import CardContent from '@mui/material/CardContent';
import Chip from '@mui/material/Chip';
import Divider from '@mui/material/Divider';
import FormControlLabel from '@mui/material/FormControlLabel';
import Grid from '@mui/material/Grid';
import List from '@mui/material/List';
import ListItem from '@mui/material/ListItem';
import ListItemText from '@mui/material/ListItemText';
import MenuItem from '@mui/material/MenuItem';
import Stack from '@mui/material/Stack';
import Switch from '@mui/material/Switch';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import NotificationsOutlinedIcon from '@mui/icons-material/NotificationsOutlined';
import WhatsAppIcon from '@mui/icons-material/WhatsApp';
import SendIcon from '@mui/icons-material/Send';
import EditOutlinedIcon from '@mui/icons-material/EditOutlined';
import {
  ApiError,
  okData,
  saveNotificationPreferences,
  saveNotificationTemplate,
  sendNotification,
  useGetNotificationPreferences,
  useListNotificationTemplates,
  type NotificationTemplateDto,
} from '@mawi/api-client';
import { ErrorState, LoadingSkeleton, PageContainer, PageHeader, ResponsiveDialog, StatusChip, StickyActionBar } from '@mawi/ui';
import { useQueryClient } from '@tanstack/react-query';
import { useRouter } from 'next/navigation';
import { useEffect, useState } from 'react';

/** F3-FE-07: Configurações de notificações, WhatsApp Cloud API, modelos e horário de silêncio. */
export default function NotificacoesConfigPage() {
  const router = useRouter();
  const queryClient = useQueryClient();

  // Preferências
  const prefQuery = useGetNotificationPreferences();
  const prefs = okData(prefQuery.data);

  // Modelos
  const templatesQuery = useListNotificationTemplates();
  const templates = okData(templatesQuery.data) ?? [];

  // Estados locais de preferências
  const [whatsAppEnabled, setWhatsAppEnabled] = useState(true);
  const [emailEnabled, setEmailEnabled] = useState(true);
  const [quietStart, setQuietStart] = useState('21:00');
  const [quietEnd, setQuietEnd] = useState('08:00');

  // Edição de template
  const [editingTemplate, setEditingTemplate] = useState<NotificationTemplateDto | null>(null);
  const [templateSubject, setTemplateSubject] = useState('');
  const [templateBody, setTemplateBody] = useState('');
  const [templateActive, setTemplateActive] = useState(true);
  const [templateSaving, setTemplateSaving] = useState(false);

  // Teste de disparo
  const [testChannel, setTestChannel] = useState<'WhatsApp' | 'Email'>('WhatsApp');
  const [testRecipient, setTestRecipient] = useState('');
  const [testSubject, setTestSubject] = useState('Teste de Notificação');
  const [testBody, setTestBody] = useState('Olá! Este é um teste da integração oficial de notificações da MAWI.');
  const [testing, setTesting] = useState(false);
  const [testSuccess, setTestSuccess] = useState<string | null>(null);

  const [savingPrefs, setSavingPrefs] = useState(false);
  const [globalSuccess, setGlobalSuccess] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    if (prefs) {
      setWhatsAppEnabled(prefs.whatsAppEnabled);
      setEmailEnabled(prefs.emailEnabled);
      setQuietStart(prefs.quietHoursStart ?? '21:00');
      setQuietEnd(prefs.quietHoursEnd ?? '08:00');
    }
  }, [prefs]);

  if (prefQuery.isLoading || templatesQuery.isLoading) {
    return <PageContainer><LoadingSkeleton /></PageContainer>;
  }

  if (prefQuery.isError || templatesQuery.isError) {
    return (
      <PageContainer>
        <ErrorState onRetry={() => { prefQuery.refetch(); templatesQuery.refetch(); }} />
      </PageContainer>
    );
  }

  const handleSavePreferences = async () => {
    setSavingPrefs(true);
    setError(null);
    setGlobalSuccess(null);
    try {
      await saveNotificationPreferences({
        whatsAppEnabled,
        emailEnabled,
        quietHoursStart: quietStart,
        quietHoursEnd: quietEnd,
      });
      await queryClient.invalidateQueries();
      setGlobalSuccess('Preferências e horários de silêncio atualizados com sucesso!');
    } catch (e) {
      setError(e instanceof ApiError ? e.message : 'Não foi possível salvar as preferências.');
    } finally {
      setSavingPrefs(false);
    }
  };

  const handleOpenEditTemplate = (t: NotificationTemplateDto) => {
    setEditingTemplate(t);
    setTemplateSubject(t.subject ?? '');
    setTemplateBody(t.body);
    setTemplateActive(t.isActive);
    setError(null);
  };

  const handleSaveTemplate = async () => {
    if (!editingTemplate) return;
    setTemplateSaving(true);
    setError(null);
    try {
      await saveNotificationTemplate(editingTemplate.channel, editingTemplate.code, {
        subject: templateSubject.trim() || null,
        body: templateBody,
        isActive: templateActive,
      });
      await queryClient.invalidateQueries();
      setEditingTemplate(null);
      setGlobalSuccess(`Modelo "${editingTemplate.code}" atualizado com sucesso!`);
    } catch (e) {
      setError(e instanceof ApiError ? e.message : 'Não foi possível salvar o modelo.');
    } finally {
      setTemplateSaving(false);
    }
  };

  const handleSendTest = async () => {
    if (!testRecipient.trim()) {
      setError('Informe o número ou e-mail de destino para o teste.');
      return;
    }
    setTesting(true);
    setError(null);
    setTestSuccess(null);
    try {
      await sendNotification({
        channel: testChannel,
        recipient: testRecipient.trim(),
        subject: testChannel === 'Email' ? testSubject : null,
        body: testBody,
      });
      setTestSuccess(`Mensagem de teste enfileirada para ${testRecipient.trim()} no canal ${testChannel}!`);
    } catch (e) {
      setError(e instanceof ApiError ? e.message : 'Não foi possível enviar mensagem de teste.');
    } finally {
      setTesting(false);
    }
  };

  return (
    <PageContainer maxWidth="md">
      <PageHeader
        title="Notificações e WhatsApp"
        subtitle="Configure os canais oficiais de envio, modelos de mensagem e regras de horário de silêncio."
        onBack={() => router.push('/configuracoes')}
      />

      <Stack spacing={3}>
        {error && <Alert severity="error" onClose={() => setError(null)}>{error}</Alert>}
        {globalSuccess && <Alert severity="success" onClose={() => setGlobalSuccess(null)}>{globalSuccess}</Alert>}

        {/* Conexão Oficial WhatsApp Cloud API */}
        <Card variant="outlined">
          <CardContent>
            <Stack direction="row" spacing={1.5} alignItems="center" sx={{ mb: 1 }}>
              <WhatsAppIcon color="success" />
              <Typography variant="subtitle1" sx={{ fontWeight: 600 }}>WhatsApp Business Cloud API</Typography>
              <StatusChip label="Conectado Oficial" tone="success" />
            </Stack>
            <Typography variant="body2" color="text.secondary" sx={{ mb: 2 }}>
              Envio automatizado de mensagens de pedido, comprovante de compra e atualizações de status via Meta WhatsApp Business Cloud API oficial com suporte a opt-out e respostas rápidas.
            </Typography>
            <Stack direction={{ xs: 'column', sm: 'row' }} spacing={2}>
              <FormControlLabel
                control={<Switch checked={whatsAppEnabled} onChange={(e) => setWhatsAppEnabled(e.target.checked)} />}
                label="Canal WhatsApp ativado"
              />
              <FormControlLabel
                control={<Switch checked={emailEnabled} onChange={(e) => setEmailEnabled(e.target.checked)} />}
                label="Canal E-mail ativado"
              />
            </Stack>
          </CardContent>
        </Card>

        {/* Horário de Silêncio */}
        <Card variant="outlined">
          <CardContent>
            <Stack direction="row" spacing={1} alignItems="center" sx={{ mb: 1 }}>
              <NotificationsOutlinedIcon color="primary" />
              <Typography variant="subtitle1" sx={{ fontWeight: 600 }}>Horário de Silêncio (RN-NOT-02)</Typography>
            </Stack>
            <Typography variant="body2" color="text.secondary" sx={{ mb: 2 }}>
              Mensagens não emergenciais e avisos ficam pausados na fila durante o período de silêncio configurado, sendo despachadas automaticamente assim que o horário terminar.
            </Typography>
            <Grid container spacing={2}>
              <Grid size={{ xs: 12, sm: 6 }}>
                <TextField
                  fullWidth
                  label="Início do silêncio (horário)"
                  value={quietStart}
                  onChange={(e) => setQuietStart(e.target.value)}
                  placeholder="21:00"
                  helperText="Ex.: 21:00"
                />
              </Grid>
              <Grid size={{ xs: 12, sm: 6 }}>
                <TextField
                  fullWidth
                  label="Fim do silêncio (horário)"
                  value={quietEnd}
                  onChange={(e) => setQuietEnd(e.target.value)}
                  placeholder="08:00"
                  helperText="Ex.: 08:00"
                />
              </Grid>
            </Grid>
          </CardContent>
        </Card>

        {/* Modelos de Mensagens */}
        <Card variant="outlined">
          <CardContent>
            <Typography variant="subtitle1" sx={{ fontWeight: 600, mb: 1 }}>
              Modelos de Notificação Transacional (Templates)
            </Typography>
            <Typography variant="body2" color="text.secondary" sx={{ mb: 2 }}>
              Modelos utilizados nos disparos de confirmação de pedido, pagamento aprovado e avisos de cancelamento:
            </Typography>

            <List disablePadding>
              {templates.map((tpl, i) => (
                <Box key={`${tpl.channel}-${tpl.code}`}>
                  {i > 0 && <Divider sx={{ my: 1 }} />}
                  <ListItem
                    disableGutters
                    secondaryAction={
                      <Button
                        size="small"
                        startIcon={<EditOutlinedIcon />}
                        onClick={() => handleOpenEditTemplate(tpl)}
                      >
                        Editar
                      </Button>
                    }
                  >
                    <ListItemText
                      primary={
                        <Stack direction="row" spacing={1} alignItems="center">
                          <Typography variant="body1" sx={{ fontWeight: 600 }}>{tpl.code}</Typography>
                          <Chip size="small" label={tpl.channel} color={tpl.channel === 'WhatsApp' ? 'success' : 'default'} variant="outlined" />
                          <Chip size="small" label={tpl.isActive ? 'Ativo' : 'Inativo'} color={tpl.isActive ? 'success' : 'default'} />
                        </Stack>
                      }
                      secondary={
                        <Box sx={{ mt: 0.5 }}>
                          {tpl.subject && (
                            <Typography variant="caption" sx={{ display: 'block', fontWeight: 600 }}>
                              Assunto: {tpl.subject}
                            </Typography>
                          )}
                          <Typography variant="body2" color="text.secondary" sx={{ fontStyle: 'italic', mt: 0.25 }}>
                            "{tpl.body.length > 100 ? `${tpl.body.slice(0, 100)}...` : tpl.body}"
                          </Typography>
                        </Box>
                      }
                    />
                  </ListItem>
                </Box>
              ))}
            </List>
          </CardContent>
        </Card>

        {/* Teste de Disparo Imediato */}
        <Card variant="outlined">
          <CardContent>
            <Stack direction="row" spacing={1} alignItems="center" sx={{ mb: 1 }}>
              <SendIcon color="primary" fontSize="small" />
              <Typography variant="subtitle1" sx={{ fontWeight: 600 }}>Testar Disparo de Mensagem</Typography>
            </Stack>
            <Typography variant="body2" color="text.secondary" sx={{ mb: 2 }}>
              Envie uma mensagem de teste para verificar a conectividade do canal:
            </Typography>
            {testSuccess && <Alert severity="success" sx={{ mb: 2 }} onClose={() => setTestSuccess(null)}>{testSuccess}</Alert>}
            <Grid container spacing={2}>
              <Grid size={{ xs: 12, sm: 4 }}>
                <TextField
                  select
                  fullWidth
                  label="Canal"
                  value={testChannel}
                  onChange={(e) => setTestChannel(e.target.value as 'WhatsApp' | 'Email')}
                >
                  <MenuItem value="WhatsApp">WhatsApp</MenuItem>
                  <MenuItem value="Email">E-mail</MenuItem>
                </TextField>
              </Grid>
              <Grid size={{ xs: 12, sm: 8 }}>
                <TextField
                  fullWidth
                  label={testChannel === 'WhatsApp' ? 'Telefone com DDD' : 'Endereço de e-mail'}
                  placeholder={testChannel === 'WhatsApp' ? '(11) 98765-4321' : 'destino@exemplo.com'}
                  value={testRecipient}
                  onChange={(e) => setTestRecipient(e.target.value)}
                />
              </Grid>
              {testChannel === 'Email' && (
                <Grid size={{ xs: 12 }}>
                  <TextField
                    fullWidth
                    label="Assunto do e-mail"
                    value={testSubject}
                    onChange={(e) => setTestSubject(e.target.value)}
                  />
                </Grid>
              )}
              <Grid size={{ xs: 12 }}>
                <TextField
                  fullWidth
                  multiline
                  rows={2}
                  label="Texto da mensagem"
                  value={testBody}
                  onChange={(e) => setTestBody(e.target.value)}
                />
              </Grid>
              <Grid size={{ xs: 12 }}>
                <Button
                  variant="outlined"
                  startIcon={<SendIcon />}
                  onClick={handleSendTest}
                  disabled={testing || !testRecipient.trim()}
                >
                  {testing ? 'Enviando...' : 'Enviar teste'}
                </Button>
              </Grid>
            </Grid>
          </CardContent>
        </Card>
      </Stack>

      <StickyActionBar>
        <Button variant="contained" onClick={handleSavePreferences} disabled={savingPrefs}>
          {savingPrefs ? 'Salvando...' : 'Salvar preferências'}
        </Button>
      </StickyActionBar>

      {/* Diálogo de Edição de Template */}
      {editingTemplate && (
        <ResponsiveDialog
          open
          title={`Editar modelo: ${editingTemplate.code}`}
          onClose={() => setEditingTemplate(null)}
          actions={
            <>
              <Button onClick={() => setEditingTemplate(null)}>Cancelar</Button>
              <Button variant="contained" onClick={handleSaveTemplate} disabled={templateSaving || !templateBody.trim()}>
                {templateSaving ? 'Salvando...' : 'Salvar modelo'}
              </Button>
            </>
          }
        >
          <Stack spacing={2} sx={{ pt: 1, minWidth: { sm: 420 } }}>
            <Typography variant="body2" color="text.secondary">
              Variáveis dinâmicas como <code>{'{{order_number}}'}</code>, <code>{'{{customer_name}}'}</code> e <code>{'{{total}}'}</code> serão preenchidas automaticamente no despacho.
            </Typography>
            {editingTemplate.channel === 'Email' && (
              <TextField
                label="Assunto do e-mail"
                value={templateSubject}
                onChange={(e) => setTemplateSubject(e.target.value)}
              />
            )}
            <TextField
              multiline
              rows={5}
              label="Corpo da mensagem"
              value={templateBody}
              onChange={(e) => setTemplateBody(e.target.value)}
            />
            <FormControlLabel
              control={<Switch checked={templateActive} onChange={(e) => setTemplateActive(e.target.checked)} />}
              label="Modelo ativo"
            />
          </Stack>
        </ResponsiveDialog>
      )}
    </PageContainer>
  );
}
