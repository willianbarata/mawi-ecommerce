// Vídeo narrado da demonstração, na horizontal (1920×1080) e na vertical (1080×1920):
//  1. Gancho animado (≈3 s): o momento mais forte do próprio vídeo, em movimento e com zoom lento, a frase de
//     impacto entrando na tela e a voz de abertura — para prender quem assiste nos primeiros segundos.
//  2. Corpo: a gravação com legendas; cada fala entra no seu passo. Se a fala for mais longa que o passo,
//     a imagem segura o último quadro até ela terminar (a voz nunca é acelerada).
//  3. Encerramento animado com a marca e a fala final.
// Voz: ElevenLabs (demos/.env → ELEVENLABS_API_KEY, opcional ELEVENLABS_VOICE_ID). Sem chave válida,
// DEMO_TTS=dry gera silêncio com a duração estimada (para conferir o ritmo).
// Uso: node demos/narrate.mjs cardapio [--vertical] [--horizontal]   (padrão: as duas)
import { createHash } from 'node:crypto';
import { execFileSync } from 'node:child_process';
import { existsSync, mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { BG, BOLD, FONT, compose, textFiles, wrap } from './compose.mjs';

const ACCENT = '0xffc107';
const ROOT = resolve('demos');
const OUT = join(ROOT, 'out');
const VOICE_DIR = join(OUT, 'voz');
mkdirSync(VOICE_DIR, { recursive: true });

function readEnv() {
  const file = join(ROOT, '.env');
  const env = {};
  if (existsSync(file)) {
    for (const raw of readFileSync(file, 'utf8').split(/\r?\n/)) {
      const line = raw.trim();
      if (!line || line.startsWith('#') || !line.includes('=')) continue;
      const i = line.indexOf('=');
      env[line.slice(0, i).trim()] = line.slice(i + 1).trim().replace(/^["']|["']$/g, '');
    }
  }
  return { ...env, ...process.env };
}

const env = readEnv();
const DRY = env.DEMO_TTS === 'dry';
// Provedor da voz: google (Gemini TTS, chave do Google AI Studio) ou elevenlabs. Padrão: google se houver chave.
const GOOGLE_KEY = env.GOOGLE_API_KEY || env.GOOGLE_IA_STUDIO || env.GEMINI_API_KEY;
const PROVIDER = env.DEMO_TTS_PROVIDER || (GOOGLE_KEY ? 'google' : 'elevenlabs');
const GOOGLE_VOICE = env.GOOGLE_VOICE || 'Charon';
const GOOGLE_MODEL = env.GOOGLE_TTS_MODEL || 'gemini-2.5-flash-preview-tts';
// Voz multilíngue padrão da ElevenLabs (fala português); troque em ELEVENLABS_VOICE_ID.
const VOICE = env.ELEVENLABS_VOICE_ID || 'EXAVITQu4vr4xnSDxMaL';
const MODEL = env.ELEVENLABS_MODEL || 'eleven_multilingual_v2';

const probe = (file) => Number(execFileSync('ffprobe', ['-v', 'error', '-show_entries', 'format=duration', '-of', 'csv=p=0', file]).toString().trim());
const ff = (args) => execFileSync('ffmpeg', ['-y', '-loglevel', 'error', ...args], { stdio: 'inherit' });

const sleep = (ms) => new Promise((r) => setTimeout(r, ms));

/** Gemini TTS: devolve PCM 16 bits 24 kHz mono, convertido para MP3. Tenta de novo quando bate no limite de uso. */
async function speakGoogle(text, style, file) {
  const prompt = `${style}: ${text}`;
  for (let attempt = 1; ; attempt++) {
    const res = await fetch(`https://generativelanguage.googleapis.com/v1beta/models/${GOOGLE_MODEL}:generateContent`, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json', 'x-goog-api-key': GOOGLE_KEY },
      body: JSON.stringify({
        contents: [{ parts: [{ text: prompt }] }],
        generationConfig: { responseModalities: ['AUDIO'], speechConfig: { voiceConfig: { prebuiltVoiceConfig: { voiceName: GOOGLE_VOICE } } } },
      }),
    });
    if (res.status === 429 || res.status >= 500) {
      if (attempt >= 20) throw new Error(`Google TTS ${res.status}: ${(await res.text()).slice(0, 300)}`);
      const wait = Math.min(60_000, 5_000 * attempt);
      console.log(`  limite do Google (${res.status}) — aguardando ${wait / 1000}s…`);
      await sleep(wait);
      continue;
    }
    if (!res.ok) throw new Error(`Google TTS ${res.status}: ${(await res.text()).slice(0, 300)}`);
    const data = await res.json();
    const inline = data.candidates?.[0]?.content?.parts?.find((p) => p.inlineData)?.inlineData;
    if (!inline) throw new Error(`Google TTS sem áudio: ${JSON.stringify(data).slice(0, 300)}`);
    const pcm = `${file}.pcm`;
    writeFileSync(pcm, Buffer.from(inline.data, 'base64'));
    // Tira o silêncio do começo e do fim para o encaixe ficar justo.
    ff(['-f', 's16le', '-ar', '24000', '-ac', '1', '-i', pcm, '-af', 'silenceremove=start_periods=1:start_threshold=-45dB,areverse,silenceremove=start_periods=1:start_threshold=-45dB,areverse', '-ar', '44100', '-b:a', '160k', file]);
    return;
  }
}

const STYLE_HOOK = 'Leia em português do Brasil, como a abertura de um comercial: animado, confiante, ritmo rápido e envolvente';
const STYLE_STEP = 'Leia em português do Brasil, explicando com clareza e simpatia, ritmo natural de apresentação de produto';

/** Áudio da fala (cache por texto + voz): Google ou ElevenLabs, ou silêncio estimado no modo de ensaio. */
async function speak(text, style = STYLE_STEP) {
  const voiceTag = DRY ? 'dry' : PROVIDER === 'google' ? `g:${GOOGLE_VOICE}:${GOOGLE_MODEL}:${style}` : `e:${VOICE}:${MODEL}`;
  const id = createHash('sha1').update(`${voiceTag}|${text}`).digest('hex').slice(0, 16);
  const file = join(VOICE_DIR, `${id}.${DRY ? 'wav' : 'mp3'}`);
  if (existsSync(file)) return file;
  if (DRY) {
    const seconds = Math.max(1.2, text.length / 15);
    ff(['-f', 'lavfi', '-i', `anullsrc=r=44100:cl=stereo`, '-t', seconds.toFixed(2), file]);
    return file;
  }
  if (PROVIDER === 'google') {
    await speakGoogle(text, style, file);
    return file;
  }
  if (!env.ELEVENLABS_API_KEY) throw new Error('Falta ELEVENLABS_API_KEY em demos/.env (ou use DEMO_TTS=dry).');
  const res = await fetch(`https://api.elevenlabs.io/v1/text-to-speech/${VOICE}?output_format=mp3_44100_128`, {
    method: 'POST',
    headers: { 'xi-api-key': env.ELEVENLABS_API_KEY, 'Content-Type': 'application/json', Accept: 'audio/mpeg' },
    body: JSON.stringify({
      text,
      model_id: MODEL,
      language_code: 'pt',
      voice_settings: { stability: 0.45, similarity_boost: 0.8, style: 0.35, use_speaker_boost: true, speed: 1.05 },
    }),
  });
  if (!res.ok) throw new Error(`ElevenLabs ${res.status}: ${(await res.text()).slice(0, 300)}`);
  writeFileSync(file, Buffer.from(await res.arrayBuffer()));
  return file;
}

/** Abertura: trecho do próprio vídeo em movimento, escurecido, com zoom lento + frase de impacto animada. */
function hookClip(name, orient, body, hook, voice, from, tf) {
  const { W, H } = orient;
  const voiceLen = probe(voice);
  const D = Math.max(3.2, voiceLen + 0.5);
  const file = join(OUT, name, `hook-${orient.tag}.mp4`);
  const vertical = orient.tag === 'v';
  const headSize = vertical ? 92 : 96;
  const headY = vertical ? 'h*0.27' : 'h*0.24';
  const subY = vertical ? 300 : 250;
  const band = vertical ? { y: 0.2, h: 0.36 } : { y: 0.17, h: 0.5 };
  const sub = wrap(hook.sub, vertical ? 30 : 60);
  // Entrada da frase: sobe 60 px e aparece em 0,4 s (curva suave).
  const enter = (t0) => `if(lt(t,${t0}),0,min(1,(t-${t0})/0.4))`;
  const rise = (t0, dist) => `${dist}*pow(max(0,1-(t-${t0})/0.4),2)`;
  const f = [
    `[0:v]trim=start=${from.toFixed(2)}:duration=${D.toFixed(2)},setpts=PTS-STARTPTS,fps=30,` +
      `scale=w='${W}*(1.04+0.10*t/${D.toFixed(2)})':h=-2:eval=frame,crop=${W}:${H},` +
      `eq=brightness=-0.18:saturation=1.15,gblur=sigma=1.2[bg]`,
    // Faixas escuras atrás do texto para dar contraste.
    `[bg]drawbox=x=0:y=ih*${band.y}:w=iw:h=ih*${band.h}:color=black@0.72:t=fill[b1]`,
    // Barra de destaque cresce a partir do centro.
    `[b1]drawbox=x='(iw-min(${vertical ? 520 : 640},max(0,(t-0.15)*1800)))/2':y=ih*${band.y}:w='min(${vertical ? 520 : 640},max(0,(t-0.15)*1800))':h=10:color=${ACCENT}@1:t=fill[b2]`,
    `[b2]drawtext=expansion=normal:fontfile='${BOLD}':textfile='${tf(hook.headline)}':text_align=C:line_spacing=14:fontsize=${headSize}:fontcolor=white:` +
      `alpha='${enter(0.15)}':x=(w-text_w)/2:y='${headY}+${rise(0.15, 60)}'[t1]`,
    `[t1]drawtext=expansion=normal:fontfile='${FONT}':textfile='${tf(sub)}':text_align=C:line_spacing=8:fontsize=${vertical ? 46 : 44}:fontcolor=${ACCENT}:` +
      `alpha='${enter(0.9)}':x=(w-text_w)/2:y='${headY}+${subY}+${rise(0.9, 40)}'[t2]`,
    `[t2]drawtext=expansion=none:fontfile='${BOLD}':textfile='${tf('MAWI')}':fontsize=36:fontcolor=black:box=1:boxcolor=${ACCENT}@1:boxborderw=14:x=40:y=40[v]`,
    `[1:a]adelay=200|200,apad,atrim=0:${D.toFixed(2)}[a]`,
  ];
  const filter = join(OUT, name, `hook-${orient.tag}.txt`);
  writeFileSync(filter, f.join(';\n'), 'utf8');
  ff(['-i', body, '-i', voice, '-/filter_complex', filter, '-map', '[v]', '-map', '[a]', '-t', D.toFixed(2), '-c:v', 'libx264', '-preset', 'medium', '-crf', '20', '-r', '30', '-pix_fmt', 'yuv420p', '-c:a', 'aac', '-b:a', '160k', '-ar', '44100', '-ac', '2', file]);
  return file;
}

/** Corpo: legenda a legenda, encaixa a fala; se ela for mais longa que o passo, congela o último quadro. */
function narratedBody(name, orient, body, start, captions, voices) {
  const bodyLen = probe(body);
  const cuts = captions.map((c) => Math.max(0, c.at / 1000 - start));
  const f = [];
  const delays = [];
  const segs = [];
  // Antes da 1ª legenda (≈0,3 s).
  if (cuts[0] > 0.05) segs.push({ a: 0, b: cuts[0], extra: 0 });
  let outT = cuts[0] > 0.05 ? cuts[0] : 0;
  captions.forEach((_, i) => {
    const a = cuts[i];
    const b = i + 1 < cuts.length ? cuts[i + 1] : bodyLen;
    const L = Math.max(0.1, b - a);
    const A = probe(voices[i]);
    const extra = Math.max(0, A + 0.45 - L);
    segs.push({ a, b, extra });
    delays.push(Math.round((outT + 0.15) * 1000));
    outT += L + extra;
  });
  segs.forEach((s, i) => {
    f.push(`[0:v]trim=start=${s.a.toFixed(3)}:end=${s.b.toFixed(3)},setpts=PTS-STARTPTS${s.extra > 0 ? `,tpad=stop_mode=clone:stop_duration=${s.extra.toFixed(3)}` : ''}[s${i}]`);
  });
  f.push(`${segs.map((_, i) => `[s${i}]`).join('')}concat=n=${segs.length}:v=1:a=0[v]`);
  voices.forEach((_, i) => f.push(`[${i + 1}:a]adelay=${delays[i]}|${delays[i]}[a${i}]`));
  f.push(`${voices.map((_, i) => `[a${i}]`).join('')}amix=inputs=${voices.length}:normalize=0:dropout_transition=0,apad,atrim=0:${outT.toFixed(2)}[a]`);
  const filter = join(OUT, name, `narr-${orient.tag}.txt`);
  writeFileSync(filter, f.join(';\n'), 'utf8');
  const file = join(OUT, name, `narrated-${orient.tag}.mp4`);
  ff(['-i', body, ...voices.flatMap((v) => ['-i', v]), '-/filter_complex', filter, '-map', '[v]', '-map', '[a]', '-c:v', 'libx264', '-preset', 'medium', '-crf', '20', '-r', '30', '-pix_fmt', 'yuv420p', '-c:a', 'aac', '-b:a', '160k', '-ar', '44100', '-ac', '2', file]);
  return file;
}

/** Encerramento: marca que "pula" para a tela, os módulos embaixo e a fala final. */
function outroClip(name, orient, outro, voice, scripts, tf) {
  const { W, H } = orient;
  const D = Math.max(3.5, probe(voice) + 0.8);
  const vertical = orient.tag === 'v';
  const file = join(OUT, name, `outro-${orient.tag}.mp4`);
  const subs = wrap(scripts.outroSubtitle, vertical ? 28 : 70);
  const f = [
    `color=c=${BG}:s=${W}x${H}:r=30:d=${D.toFixed(2)}[bg]`,
    `[bg]drawbox=x=(iw-'min(560,max(0,(t-0.2)*1600))')/2:y=ih/2+${vertical ? 10 : 0}:w='min(560,max(0,(t-0.2)*1600))':h=8:color=${ACCENT}@1:t=fill[b]`,
    `[b]drawtext=expansion=normal:fontfile='${BOLD}':textfile='${tf('MAWI')}':fontsize=150:fontcolor=white:alpha='min(1,t/0.35)':x=(w-text_w)/2:y='h/2-text_h-30+40*pow(max(0,1-t/0.35),2)'[t1]`,
    `[t1]drawtext=expansion=normal:fontfile='${FONT}':textfile='${tf(subs)}':text_align=C:line_spacing=10:fontsize=${vertical ? 44 : 42}:fontcolor=${ACCENT}:alpha='if(lt(t,0.6),0,min(1,(t-0.6)/0.4))':x=(w-text_w)/2:y=h/2+50[v]`,
    `[0:a]adelay=150|150,apad,atrim=0:${D.toFixed(2)}[a]`,
  ];
  const filter = join(OUT, name, `outro-${orient.tag}.txt`);
  writeFileSync(filter, f.join(';\n'), 'utf8');
  ff(['-i', voice, '-/filter_complex', filter, '-map', '[v]', '-map', '[a]', '-t', D.toFixed(2), '-c:v', 'libx264', '-preset', 'medium', '-crf', '20', '-r', '30', '-pix_fmt', 'yuv420p', '-c:a', 'aac', '-b:a', '160k', '-ar', '44100', '-ac', '2', file]);
  return file;
}

async function render(name, vertical) {
  const narration = JSON.parse(readFileSync(join(ROOT, 'narration.json'), 'utf8'))[name];
  const scripts = JSON.parse(readFileSync(join(ROOT, 'scripts.json'), 'utf8'))[name];
  if (!narration) throw new Error(`Sem narração para "${name}" em demos/narration.json`);
  const orient = vertical ? { tag: 'v', W: 1080, H: 1920 } : { tag: 'h', W: 1920, H: 1080 };
  const tf = textFiles(join(OUT, name, `text-narr-${orient.tag}`));

  const { output: body, start, captions } = compose(name, { vertical, body: true });
  const { output: clean } = compose(name, { vertical, body: true, clean: true });
  if (captions.length !== narration.steps.length) throw new Error(`${name}: ${captions.length} legendas e ${narration.steps.length} falas — ajuste demos/narration.json`);

  const hookVoice = await speak(narration.hook.voice, STYLE_HOOK);
  const voices = [];
  for (const line of narration.steps) voices.push(await speak(line));
  const outroVoice = await speak(narration.outro, STYLE_HOOK);

  // Momento do gancho: o passo escolhido (hook.fromStep) ou o de ~60% da história.
  const step = narration.hook.fromStep ?? Math.floor(captions.length * 0.6);
  const from = Math.max(0, captions[step].at / 1000 - start);
  const parts = [
    hookClip(name, orient, clean, narration.hook, hookVoice, from, tf),
    narratedBody(name, orient, body, start, captions, voices),
    outroClip(name, orient, narration.outro, outroVoice, scripts, tf),
  ];
  const list = join(OUT, name, `parts-${orient.tag}.txt`);
  writeFileSync(list, parts.map((p) => `file '${p.replaceAll('\\', '/')}'`).join('\n'), 'utf8');
  const final = join(OUT, `${name}${vertical ? '-vertical' : ''}-narrado.mp4`);
  ff(['-f', 'concat', '-safe', '0', '-i', list, '-c', 'copy', '-movflags', '+faststart', final]);
  console.log(`ok: ${final} (${probe(final).toFixed(1)} s)${DRY ? ' [ensaio sem voz]' : ''}`);
}

const name = process.argv[2];
if (!name) throw new Error('Uso: node demos/narrate.mjs cardapio [--vertical] [--horizontal]');
const only = process.argv.includes('--vertical') ? [true] : process.argv.includes('--horizontal') ? [false] : [false, true];
for (const vertical of only) await render(name, vertical);
