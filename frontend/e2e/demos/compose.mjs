// Monta o vídeo da demonstração a partir das gravações (timeline.json):
//  - horizontal 1920×1080: celular à esquerda, painel à direita (ou uma tela só centralizada);
//  - vertical 1080×1920 (--vertical): painel em cima, celular embaixo (Reels/Shorts/TikTok);
//  - legendas dos passos com quebra de linha, rótulos das telas;
//  - cartões simples de abertura/encerramento, ou só o corpo (--body) para a narração (narrate.mjs) montar
//    a abertura animada e o encerramento.
// Uso: node demos/compose.mjs cardapio [--vertical] [--body]
import { execFileSync } from 'node:child_process';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

export const BG = '0x1b2430';
export const FONT = 'C\\:/Windows/Fonts/segoeui.ttf';
export const BOLD = 'C\\:/Windows/Fonts/segoeuib.ttf';

/** Quebra o texto em linhas de até `max` caracteres (sem cortar palavras). */
export function wrap(text, max) {
  const lines = [];
  let line = '';
  for (const word of text.split(/\s+/)) {
    if (line && (line + ' ' + word).length > max) {
      lines.push(line);
      line = word;
    } else line = line ? `${line} ${word}` : word;
  }
  if (line) lines.push(line);
  return lines.join('\n');
}

/** Gera arquivos de texto (UTF-8) para o drawtext: evita escapar acentos, dois-pontos e aspas no filtro. */
export function textFiles(dir) {
  mkdirSync(dir, { recursive: true });
  let n = 0;
  return (text) => {
    const file = join(dir, `t${n++}.txt`);
    writeFileSync(file, text, 'utf8');
    return file.replaceAll('\\', '/').replace(':', '\\:');
  };
}

export function compose(name, { vertical = false, body = false, clean = false } = {}) {
  const dir = resolve('demos/out', name);
  const meta = JSON.parse(readFileSync(join(dir, 'timeline.json'), 'utf8'));
  const scripts = JSON.parse(readFileSync(resolve('demos/scripts.json'), 'utf8'))[name];
  const W = vertical ? 1080 : 1920;
  const H = vertical ? 1920 : 1080;
  const tf = textFiles(join(dir, vertical ? 'text-v' : 'text-h'));

  const intro = body ? 0 : scripts.intro ?? 3.5;
  const firstCaption = (meta.captions[0]?.at ?? 0) / 1000;
  const start = Math.max(0, firstCaption - 0.3); // corta o carregamento antes da 1ª legenda
  const length = meta.duration / 1000 - start;
  const outro = body ? 0 : 4;
  const total = intro + length + outro;

  // Layout das telas.
  const screens = scripts.layout.map((screenName) => meta.screens.find((s) => s.name === screenName));
  const placed = [];
  let capY;
  let capSize;
  let capChars;
  if (!vertical) {
    const top = 70, contentH = 860;
    if (screens.length === 1) {
      const [s] = screens;
      const h = Math.min(contentH, Math.round((s.height / s.width) * (W - 100)));
      const w = Math.round((s.width / s.height) * h);
      placed.push({ s, w, h, x: Math.round((W - w) / 2), y: top });
    } else {
      const [phone, panel] = screens;
      const phoneW = Math.round((phone.width / phone.height) * contentH);
      const panelW = W - phoneW - 3 * 50, panelH = Math.round((panel.height / panel.width) * panelW);
      placed.push({ s: phone, w: phoneW, h: contentH, x: 50, y: top });
      placed.push({ s: panel, w: panelW, h: panelH, x: 50 + phoneW + 50, y: top + Math.round((contentH - panelH) / 2) });
    }
    capY = top + contentH + 30;
    capSize = 40;
    capChars = 80;
  } else {
    // Vertical: título no topo, painel (largura total) em cima e celular grande embaixo.
    if (screens.length === 1) {
      // Tela única (ex.: caixa): inteira em cima e, embaixo, um zoom da área central, onde abrem as janelas.
      const [s] = screens;
      const w = W - 40, h = Math.round((s.height / s.width) * w);
      placed.push({ s, w, h, x: 20, y: 190 });
      const crop = { w: Math.round(s.width * 0.53), h: Math.round(s.height * 0.74) };
      crop.x = Math.round((s.width - crop.w) / 2);
      crop.y = Math.round(s.height * 0.07);
      const zw = W - 40, zh = Math.round((crop.h / crop.w) * zw);
      placed.push({ s, w: zw, h: zh, x: 20, y: 190 + h + 30, crop, noLabel: true });
    } else {
      const [phone, panel] = screens;
      const panelW = W - 40, panelH = Math.round((panel.height / panel.width) * panelW);
      placed.push({ s: panel, w: panelW, h: panelH, x: 20, y: 190 });
      const phoneH = 860, phoneW = Math.round((phone.width / phone.height) * phoneH);
      placed.push({ s: phone, w: phoneW, h: phoneH, x: Math.round((W - phoneW) / 2), y: 190 + panelH + 70 });
    }
    capY = 1700;
    capSize = 46;
    capChars = 34;
  }

  const inputs = placed.map((p) => meta.videos[p.s.name]);
  const f = [];
  f.push(`color=c=${BG}:s=${W}x${H}:r=30:d=${total.toFixed(2)}[bg]`);
  let last = 'bg';
  // Cada vídeo começa no seu offset; corta o carregamento e entra depois da abertura.
  placed.forEach((p, i) => {
    const crop = p.crop ? `crop=${p.crop.w}:${p.crop.h}:${p.crop.x}:${p.crop.y},` : '';
    f.push(`[${i}:v]fps=30,tpad=start_duration=${(p.s.offset / 1000).toFixed(3)}:start_mode=clone,trim=start=${start.toFixed(3)},setpts=PTS-STARTPTS+${intro}/TB,${crop}scale=${p.w}:${p.h}:flags=lanczos[v${i}]`);
    f.push(`[${last}][v${i}]overlay=${p.x}:${p.y}:eof_action=repeat[o${i}]`);
    last = `o${i}`;
  });

  let k = 0;
  const draw = (opts) => {
    const out = `d${k++}`;
    f.push(`[${last}]drawtext=expansion=none:${opts}[${out}]`);
    last = out;
  };
  if (vertical && !clean) draw(`fontfile='${BOLD}':textfile='${tf(scripts.title)}':fontcolor=white:fontsize=52:x=(w-text_w)/2:y=70`);
  placed.filter((p) => !p.noLabel && !clean).forEach((p) => {
    const label = scripts.labels[scripts.layout.indexOf(p.s.name)];
    draw(`fontfile='${BOLD}':textfile='${tf(label)}':fontcolor=0xd9e2ec:fontsize=${vertical ? 30 : 26}:x=${vertical ? '(w-text_w)/2' : p.x}:y=${p.y - (vertical ? 48 : 44)}`);
  });

  // Legendas: faixa inferior, centralizadas, com quebra de linha.
  for (const c of clean ? [] : meta.captions) {
    const a = intro + Math.max(0, c.at / 1000 - start);
    const b = intro + Math.max(0, (c.until ?? meta.duration) / 1000 - start);
    if (b <= a) continue;
    draw(`fontfile='${BOLD}':textfile='${tf(wrap(c.text, capChars))}':text_align=C:line_spacing=8:fontcolor=white:fontsize=${capSize}:x=(w-text_w)/2:y=${capY}:box=1:boxcolor=0x000000@0.5:boxborderw=18:enable='between(t,${a.toFixed(2)},${b.toFixed(2)})'`);
  }

  if (!body) {
    const card = (from, to, title, subtitle) => {
      f.push(`[${last}]drawbox=x=0:y=0:w=${W}:h=${H}:color=${BG}@1:t=fill:enable='between(t,${from},${to})'[c${k}]`);
      last = `c${k++}`;
      draw(`fontfile='${BOLD}':textfile='${tf(title)}':text_align=C:fontcolor=white:fontsize=${vertical ? 76 : 72}:x=(w-text_w)/2:y=(h/2)-90:enable='between(t,${from},${to})'`);
      draw(`fontfile='${FONT}':textfile='${tf(wrap(subtitle, vertical ? 30 : 70))}':text_align=C:fontcolor=0xffc107:fontsize=38:x=(w-text_w)/2:y=(h/2)+20:enable='between(t,${from},${to})'`);
    };
    card(0, intro.toFixed(2), scripts.title, scripts.subtitle);
    card((intro + length).toFixed(2), total.toFixed(2), scripts.outroTitle, scripts.outroSubtitle);
  }
  f.push(`[${last}]format=yuv420p[out]`);

  const tag = `${vertical ? 'v' : 'h'}${body ? '-body' : ''}${clean ? '-clean' : ''}`;
  const filterFile = join(dir, `filter-${tag}.txt`);
  writeFileSync(filterFile, f.join(';\n'), 'utf8');
  const output = body ? join(dir, `body-${vertical ? 'v' : 'h'}${clean ? '-clean' : ''}.mp4`) : join(resolve('demos/out'), `${name}${vertical ? '-vertical' : ''}.mp4`);
  execFileSync('ffmpeg', ['-y', '-loglevel', 'error', ...inputs.flatMap((i) => ['-i', i]), '-/filter_complex', filterFile, '-map', '[out]', '-t', total.toFixed(2), '-c:v', 'libx264', '-preset', 'medium', '-crf', '20', '-r', '30', '-movflags', '+faststart', output], { stdio: 'inherit' });
  return { output, start, captions: meta.captions, duration: total, W, H };
}

if (process.argv[1] && process.argv[1].endsWith('compose.mjs')) {
  const name = process.argv[2];
  if (!name) throw new Error('Informe a demonstração: node demos/compose.mjs cardapio [--vertical] [--body]');
  const r = compose(name, { vertical: process.argv.includes('--vertical'), body: process.argv.includes('--body') });
  console.log(`ok: ${r.output} (${r.duration.toFixed(1)} s)`);
}
