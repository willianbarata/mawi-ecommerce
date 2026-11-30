// Monta o vídeo final da demonstração (1920×1080, H.264): celular à esquerda, painel à direita,
// rótulos das telas, legendas dos passos (timeline.json) e cartões de abertura/encerramento.
// Uso: node demos/compose.mjs cardapio
import { execFileSync } from 'node:child_process';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const name = process.argv[2];
if (!name) throw new Error('Informe a demonstração: node demos/compose.mjs cardapio');
const dir = resolve('demos/out', name);
const meta = JSON.parse(readFileSync(join(dir, 'timeline.json'), 'utf8'));
const scripts = JSON.parse(readFileSync(resolve('demos/scripts.json'), 'utf8'))[name];

const W = 1920, H = 1080, BG = '0x1b2430';
const FONT = 'C\\:/Windows/Fonts/segoeui.ttf';
const BOLD = 'C\\:/Windows/Fonts/segoeuib.ttf';
const textDir = join(dir, 'text');
mkdirSync(textDir, { recursive: true });
let n = 0;
/** Texto em arquivo (UTF-8): evita escapar acentos, dois-pontos e aspas no filtro. */
const tf = (text) => {
  const p = join(textDir, `t${n++}.txt`).replaceAll('\\', '/').replace(':', '\\:');
  writeFileSync(p.replace('\\:', ':'), text, 'utf8');
  return p;
};

const intro = scripts.intro ?? 3.5; // segundos de abertura (cobre o carregamento das páginas)
const firstCaption = meta.captions[0]?.at / 1000 ?? 0;
const start = Math.max(0, firstCaption - 0.3); // corta o carregamento antes da 1ª legenda
const body = meta.duration / 1000 - start;
const outro = 4;
const total = intro + body + outro;

// Layout: telas lado a lado abaixo dos rótulos; legenda numa faixa embaixo.
const [phone, panel] = scripts.layout.map((screenName) => meta.screens.find((s) => s.name === screenName));
const phoneH = 860, phoneW = Math.round((phone.width / phone.height) * phoneH);
const panelW = W - phoneW - 3 * 50, panelH = Math.round((panel.height / panel.width) * panelW);
const top = 70;
const phoneX = 50, panelX = phoneX + phoneW + 50;

const inputs = [meta.videos[phone.name], meta.videos[panel.name]];
const f = [];
f.push(`color=c=${BG}:s=${W}x${H}:r=30:d=${total.toFixed(2)}[bg]`);
// Cada vídeo começa no seu offset; corta o carregamento e entra depois da abertura.
const prep = (i, s, w, h) =>
  `[${i}:v]fps=30,tpad=start_duration=${(s.offset / 1000).toFixed(3)}:start_mode=clone,trim=start=${start.toFixed(3)},setpts=PTS-STARTPTS+${intro}/TB,scale=${w}:${h}:flags=lanczos[v${i}]`;
f.push(prep(0, phone, phoneW, phoneH));
f.push(prep(1, panel, panelW, panelH));
f.push(`[bg][v0]overlay=${phoneX}:${top}:eof_action=repeat[a]`);
f.push(`[a][v1]overlay=${panelX}:${top + Math.round((phoneH - panelH) / 2)}:eof_action=repeat[b]`);

let last = 'b';
const draw = (opts) => {
  const out = `d${n}`;
  f.push(`[${last}]drawtext=expansion=none:${opts}[${out}]`);
  last = out;
};
// Rótulos das telas.
draw(`fontfile='${BOLD}':textfile='${tf(scripts.labels[0])}':fontcolor=0xd9e2ec:fontsize=26:x=${phoneX}:y=${top - 44}`);
draw(`fontfile='${BOLD}':textfile='${tf(scripts.labels[1])}':fontcolor=0xd9e2ec:fontsize=26:x=${panelX}:y=${top + Math.round((phoneH - panelH) / 2) - 44}`);

// Legendas: faixa inferior, centralizada.
const capY = top + phoneH + 30;
for (const c of meta.captions) {
  const a = intro + Math.max(0, c.at / 1000 - start);
  const b = intro + Math.max(0, (c.until ?? meta.duration) / 1000 - start);
  if (b <= a) continue;
  draw(`fontfile='${BOLD}':textfile='${tf(c.text)}':fontcolor=white:fontsize=40:x=(w-text_w)/2:y=${capY}:box=1:boxcolor=0x000000@0.45:boxborderw=18:enable='between(t,${a.toFixed(2)},${b.toFixed(2)})'`);
}

// Abertura e encerramento: cartão por cima de tudo.
const card = (from, to, title, subtitle) => {
  f.push(`[${last}]drawbox=x=0:y=0:w=${W}:h=${H}:color=${BG}@1:t=fill:enable='between(t,${from},${to})'[c${n}]`);
  last = `c${n++}`;
  draw(`fontfile='${BOLD}':textfile='${tf(title)}':fontcolor=white:fontsize=72:x=(w-text_w)/2:y=(h/2)-90:enable='between(t,${from},${to})'`);
  draw(`fontfile='${FONT}':textfile='${tf(subtitle)}':fontcolor=0xffc107:fontsize=38:x=(w-text_w)/2:y=(h/2)+20:enable='between(t,${from},${to})'`);
};
card(0, intro.toFixed(2), scripts.title, scripts.subtitle);
card((intro + body).toFixed(2), total.toFixed(2), scripts.outroTitle, scripts.outroSubtitle);
f.push(`[${last}]format=yuv420p[out]`);

const filterFile = join(dir, 'filter.txt');
writeFileSync(filterFile, f.join(';\n'), 'utf8');
const output = join(resolve('demos/out'), `${name}.mp4`);
execFileSync('ffmpeg', ['-y', '-loglevel', 'error', ...inputs.flatMap((i) => ['-i', i]), '-/filter_complex', filterFile, '-map', '[out]', '-t', total.toFixed(2), '-c:v', 'libx264', '-preset', 'medium', '-crf', '20', '-movflags', '+faststart', output], { stdio: 'inherit' });
console.log(`ok: ${output} (${total.toFixed(1)} s)`);
