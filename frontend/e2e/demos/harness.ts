import type { Browser, BrowserContext, BrowserContextOptions, Locator, Page } from '@playwright/test';
import { mkdirSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';

/**
 * Gravação de demonstrações (vídeos de produto): cada "tela" é um contexto do navegador gravado em vídeo.
 * O Playwright não desenha o mouse no vídeo, então injetamos um cursor e um anel no clique;
 * os passos (legendas) ficam numa linha do tempo usada depois pelo ffmpeg (compose.mjs).
 */

export const OUT = join(process.cwd(), 'demos', 'out');

const CURSOR = `
(() => {
  const install = () => {
    if (document.getElementById('__demo_cursor')) return;
    const style = document.createElement('style');
    style.textContent = \`
      #__demo_cursor{position:fixed;z-index:2147483647;width:26px;height:26px;margin:-13px 0 0 -13px;border-radius:50%;
        background:rgba(255,193,7,.55);border:2px solid rgba(0,0,0,.55);pointer-events:none;transition:transform .12s ease;left:-50px;top:-50px}
      #__demo_cursor.down{transform:scale(.7)}
      .__demo_ring{position:fixed;z-index:2147483646;width:60px;height:60px;margin:-30px 0 0 -30px;border-radius:50%;
        border:3px solid rgba(255,193,7,.9);pointer-events:none;animation:__demo_ring .6s ease-out forwards}
      @keyframes __demo_ring{from{transform:scale(.3);opacity:1}to{transform:scale(1.4);opacity:0}}
      nextjs-portal{display:none!important}
    \`;
    document.head.appendChild(style);
    const c = document.createElement('div');
    c.id = '__demo_cursor';
    document.body.appendChild(c);
    const move = (x, y) => { c.style.left = x + 'px'; c.style.top = y + 'px'; };
    addEventListener('mousemove', (e) => move(e.clientX, e.clientY), true);
    addEventListener('mousedown', (e) => {
      c.classList.add('down');
      const r = document.createElement('div');
      r.className = '__demo_ring';
      r.style.left = e.clientX + 'px';
      r.style.top = e.clientY + 'px';
      document.body.appendChild(r);
      setTimeout(() => r.remove(), 700);
    }, true);
    addEventListener('mouseup', () => c.classList.remove('down'), true);
  };
  if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', install); else install();
})();
`;

export interface Caption {
  at: number;
  until?: number;
  text: string;
}

export class Director {
  readonly start = Date.now();
  readonly captions: Caption[] = [];
  readonly screens: Array<{ name: string; context: BrowserContext; page: Page; width: number; height: number; offset: number }> = [];

  constructor(readonly name: string) {
    mkdirSync(join(OUT, name), { recursive: true });
  }

  /** Abre uma tela gravada (celular ou desktop). */
  async screen(browser: Browser, name: string, options: BrowserContextOptions & { width: number; height: number }) {
    const { width, height, ...rest } = options;
    const context = await browser.newContext({
      ...rest,
      viewport: { width, height },
      locale: 'pt-BR',
      timezoneId: 'America/Sao_Paulo',
      ...(process.env.DEMO_NOVIDEO ? {} : { recordVideo: { dir: join(OUT, this.name, name), size: { width, height } } }),
    });
    if (!process.env.DEMO_NOCURSOR) await context.addInitScript(CURSOR);
    const offset = Date.now() - this.start;
    const page = await context.newPage();
    this.screens.push({ name, context, page, width, height, offset });
    return page;
  }

  /** Legenda do passo (aparece até a próxima). */
  say(text: string) {
    const now = Date.now() - this.start;
    const last = this.captions.at(-1);
    if (last && last.until === undefined) last.until = now;
    this.captions.push({ at: now, text });
  }

  async pause(ms = 1200) {
    await new Promise((r) => setTimeout(r, ms));
  }

  /** Move o mouse devagar até o elemento e clica (o cursor aparece no vídeo). */
  async click(page: Page, target: Locator, pauseAfter = 700) {
    await target.scrollIntoViewIfNeeded();
    const box = await target.boundingBox();
    if (box) {
      await page.mouse.move(box.x + box.width / 2, box.y + box.height / 2, { steps: 18 });
      await this.pause(250);
    }
    await target.click();
    await this.pause(pauseAfter);
  }

  /** Arrasta um elemento até outro (arrastar e soltar nativo do navegador), devagar para aparecer no vídeo. */
  async drag(page: Page, source: Locator, target: Locator) {
    const from = await source.boundingBox();
    const to = await target.boundingBox();
    if (!from || !to) throw new Error('Elemento para arrastar não está visível.');
    await page.mouse.move(from.x + from.width / 2, from.y + from.height / 2, { steps: 15 });
    await this.pause(300);
    await page.mouse.down();
    await page.mouse.move(from.x + from.width / 2 + 10, from.y + from.height / 2 + 5, { steps: 5 });
    await page.mouse.move(to.x + to.width / 2, to.y + Math.min(80, to.height / 2), { steps: 30 });
    await this.pause(300);
    await page.mouse.up();
    await this.pause(1200);
  }

  /** Digita como uma pessoa. */
  async type(page: Page, target: Locator, text: string, delay = 70) {
    await this.click(page, target, 200);
    await target.pressSequentially(text, { delay });
    await this.pause(400);
  }

  /** Rola a página suavemente. */
  async scroll(page: Page, dy: number, steps = 12) {
    for (let i = 0; i < steps; i++) {
      await page.mouse.wheel(0, dy / steps);
      await this.pause(40);
    }
    await this.pause(500);
  }

  /** Fecha as telas (o vídeo só é gravado no fim) e salva a linha do tempo para o ffmpeg. */
  async finish() {
    const end = Date.now() - this.start;
    const last = this.captions.at(-1);
    if (last && last.until === undefined) last.until = end;
    const videos: Record<string, string> = {};
    for (const s of this.screens) {
      const video = s.page.video();
      await s.context.close();
      if (video) videos[s.name] = await video.path();
    }
    writeFileSync(join(OUT, this.name, 'timeline.json'), JSON.stringify({ duration: end, captions: this.captions, videos, screens: this.screens.map((s) => ({ name: s.name, width: s.width, height: s.height, offset: s.offset })) }, null, 2));
  }
}
