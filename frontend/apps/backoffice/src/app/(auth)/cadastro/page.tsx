'use client';

import Alert from '@mui/material/Alert';
import Autocomplete from '@mui/material/Autocomplete';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Card from '@mui/material/Card';
import CardContent from '@mui/material/CardContent';
import Chip from '@mui/material/Chip';
import Link from '@mui/material/Link';
import Stack from '@mui/material/Stack';
import Step from '@mui/material/Step';
import StepLabel from '@mui/material/StepLabel';
import Stepper from '@mui/material/Stepper';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import CheckCircleOutlineIcon from '@mui/icons-material/CheckCircleOutline';
import { okData, useSearchSegments, type SegmentDto } from '@orbe/api-client';
import { BRAND_COLOR_PRESETS, CpfCnpjField, DEFAULT_BRAND, PhoneField, contrastRatio, bestTextColor } from '@orbe/ui';
import NextLink from 'next/link';
import { useRouter } from 'next/navigation';
import { useState } from 'react';

const STEPS = ['Sua conta', 'Seu negócio', 'Sua marca', 'Pronto'];
const COLORS = BRAND_COLOR_PRESETS;

interface Problem {
  title?: string;
  errors?: Record<string, string[]>;
}

/**
 * Onboarding em passos (docs/20 §20.1): conta → negócio (busca entre ~180 segmentos, CNPJ opcional
 * com consulta automática) → identidade visual → pronto (endereço da loja e checklist).
 */
export default function CadastroPage() {
  const router = useRouter();
  const [step, setStep] = useState(0);
  const [ownerName, setOwnerName] = useState('');
  const [email, setEmail] = useState('');
  const [phone, setPhone] = useState('');
  const [password, setPassword] = useState('');
  const [businessName, setBusinessName] = useState('');
  const [document, setDocument] = useState('');
  const [segmentQuery, setSegmentQuery] = useState('');
  const [segment, setSegment] = useState<SegmentDto | null>(null);
  const [color, setColor] = useState<string>(COLORS[0]);
  const [result, setResult] = useState<{ slug: string; trialEndsAt: string } | null>(null);
  const [problem, setProblem] = useState<Problem | null>(null);
  const [loading, setLoading] = useState(false);

  const segments = okData(useSearchSegments({ q: segmentQuery || undefined }).data) ?? [];

  const createAccount = async () => {
    setLoading(true);
    setProblem(null);
    const response = await fetch('/api/auth/signup', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({
        businessName,
        profileCode: segment?.profileCode,
        ownerName,
        email: email || null,
        phone: phone || null,
        password,
        document: document || null,
      }),
    });
    setLoading(false);
    if (!response.ok) {
      setProblem((await response.json().catch(() => ({ title: 'Não foi possível criar a conta.' }))) as Problem);
      return;
    }

    const created = (await response.json()) as { slug: string; trialEndsAt: string };
    setResult(created);
    setStep(2);
  };

  const saveBrand = async () => {
    setLoading(true);
    await fetch('/api/bff/api/v1/org/settings', {
      method: 'PUT',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ primaryColor: color, secondaryColor: DEFAULT_BRAND.secondary, fontFamily: 'Inter', radius: 8 }),
    });
    setLoading(false);
    setStep(3);
  };

  const fieldError = (name: string) => problem?.errors?.[name]?.[0];
  const accountValid = ownerName.trim() && (email.trim() || phone) && password.length >= 8;
  const businessValid = businessName.trim() && segment;

  return (
    <Box sx={{ minHeight: '100dvh', display: 'grid', placeItems: 'center', p: 2, bgcolor: 'background.default' }}>
      <Card sx={{ width: '100%', maxWidth: 520 }}>
        <CardContent>
          <Stepper activeStep={step} alternativeLabel sx={{ mb: 3 }}>
            {STEPS.map((label) => (
              <Step key={label}>
                <StepLabel>{label}</StepLabel>
              </Step>
            ))}
          </Stepper>

          {problem && !problem.errors && <Alert severity="error" sx={{ mb: 2 }}>{problem.title}</Alert>}

          {step === 0 && (
            <Stack spacing={2}>
              <Typography variant="h5" component="h1">Crie sua conta</Typography>
              <Typography variant="body2" color="text.secondary">14 dias grátis, sem cartão de crédito.</Typography>
              <TextField label="Seu nome" value={ownerName} onChange={(e) => setOwnerName(e.target.value)} required autoComplete="name" autoFocus error={!!fieldError('ownerName')} helperText={fieldError('ownerName')} />
              <TextField label="E-mail" type="email" value={email} onChange={(e) => setEmail(e.target.value)} autoComplete="email" error={!!fieldError('email')} helperText={fieldError('email') ?? 'Use e-mail ou celular para entrar.'} />
              <PhoneField value={phone} onChange={setPhone} />
              <TextField label="Senha" type="password" value={password} onChange={(e) => setPassword(e.target.value)} required autoComplete="new-password" helperText="Mínimo de 8 caracteres, com letras e números." />
              <Button variant="contained" size="large" disabled={!accountValid} onClick={() => setStep(1)}>Continuar</Button>
              <Typography variant="body2" sx={{ textAlign: 'center' }}>
                Já tem conta? <Link component={NextLink} href="/login">Entrar</Link>
              </Typography>
            </Stack>
          )}

          {step === 1 && (
            <Stack spacing={2}>
              <Typography variant="h5" component="h1">Conte sobre seu negócio</Typography>
              <TextField label="Nome do negócio" value={businessName} onChange={(e) => setBusinessName(e.target.value)} required autoFocus error={!!fieldError('businessName')} helperText={fieldError('businessName')} />
              <Autocomplete
                options={segments}
                value={segment}
                onChange={(_, value) => setSegment(value)}
                onInputChange={(_, value) => setSegmentQuery(value)}
                getOptionLabel={(o) => o.name}
                isOptionEqualToValue={(a, b) => a.name === b.name}
                filterOptions={(x) => x}
                noOptionsText="Nenhum segmento encontrado"
                renderOption={({ key, ...props }, option) => (
                  <li key={key} {...props}>
                    <Box>
                      <Typography>{option.name}</Typography>
                      <Typography variant="caption" color="text.secondary">{option.profileName}</Typography>
                    </Box>
                  </li>
                )}
                renderInput={(params) => <TextField {...params} label="Segmento (ex.: pizzaria, barbearia, oficina)" required />}
              />
              {segment && <Chip label={`Perfil: ${segment.profileName}`} color="primary" variant="outlined" sx={{ alignSelf: 'flex-start' }} />}
              <CpfCnpjField value={document} onChange={setDocument} label="CNPJ ou CPF (opcional)" />
              <Stack direction="row" spacing={1}>
                <Button onClick={() => setStep(0)}>Voltar</Button>
                <Button variant="contained" size="large" sx={{ flex: 1 }} disabled={!businessValid || loading} onClick={createAccount}>
                  {loading ? 'Criando…' : 'Criar conta'}
                </Button>
              </Stack>
            </Stack>
          )}

          {step === 2 && (
            <Stack spacing={2}>
              <Typography variant="h5" component="h1">Escolha a cor da sua marca</Typography>
              <Typography variant="body2" color="text.secondary">Usada no painel, na loja, no cardápio e nas mensagens. Dá para trocar depois.</Typography>
              <Stack direction="row" sx={{ flexWrap: 'wrap', gap: 1.5 }}>
                {COLORS.map((c) => (
                  <Box
                    key={c}
                    component="button"
                    type="button"
                    aria-label={`Cor ${c}`}
                    aria-pressed={color === c}
                    onClick={() => setColor(c)}
                    sx={{ width: 48, height: 48, borderRadius: '50%', bgcolor: c, cursor: 'pointer', border: 3, borderColor: color === c ? 'text.primary' : 'transparent' }}
                  />
                ))}
              </Stack>
              <Box sx={{ p: 2, borderRadius: 2, bgcolor: color, color: bestTextColor(color) }}>
                <Typography variant="h6">{businessName}</Typography>
                <Typography variant="body2">Contraste do texto: {contrastRatio(color, bestTextColor(color)).toFixed(1)}:1</Typography>
              </Box>
              <Button variant="contained" size="large" onClick={saveBrand} disabled={loading}>Continuar</Button>
            </Stack>
          )}

          {step === 3 && result && (
            <Stack spacing={2} sx={{ alignItems: 'center', textAlign: 'center' }}>
              <CheckCircleOutlineIcon color="success" sx={{ fontSize: 64 }} />
              <Typography variant="h5" component="h1">Tudo pronto!</Typography>
              <Typography>Seu endereço: <strong>{result.slug}.orbe.app</strong></Typography>
              <Typography variant="body2" color="text.secondary">
                Teste grátis até {new Date(result.trialEndsAt).toLocaleDateString('pt-BR')}. Próximos passos: cadastrar itens, convidar a equipe e configurar Pix e nota fiscal.
              </Typography>
              <Button variant="contained" size="large" fullWidth onClick={() => { router.replace('/inicio'); router.refresh(); }}>Ir para o painel</Button>
            </Stack>
          )}
        </CardContent>
      </Card>
    </Box>
  );
}
