import fs from 'node:fs';
import path from 'node:path';
import { spawn } from 'node:child_process';

const OUT_DIR = 'C:\\ADMIN\\_dev\\prankshow\\artifacts\\browser-qa\\phase-15-3';
const CHROME = 'C:\\Program Files\\Google\\Chrome\\Application\\chrome.exe';
const UD = path.join(process.env.TEMP || 'C:\\Temp', 'pg_cdp_qa');
const URL = 'http://127.0.0.1:15225/';
const CDP_PORT = 9229;

const VIEWPORTS = [
  { name: 'desktop-1920x1080', width: 1920, height: 1080, mobile: false },
  { name: 'laptop-1440x900', width: 1440, height: 900, mobile: false },
  { name: 'laptop-1366x768', width: 1366, height: 768, mobile: false },
  { name: 'small-laptop-1280x720', width: 1280, height: 720, mobile: false },
  { name: 'tablet-landscape-1024x768', width: 1024, height: 768, mobile: false },
  { name: 'tablet-portrait-768x1024', width: 768, height: 1024, mobile: true },
  { name: 'mobile-390x844', width: 390, height: 844, mobile: true },
  { name: 'mobile-375x812', width: 375, height: 812, mobile: true },
  { name: 'mobile-360x800', width: 360, height: 800, mobile: true },
  { name: 'mobile-320x720', width: 320, height: 720, mobile: true },
];

fs.mkdirSync(OUT_DIR, { recursive: true });
fs.mkdirSync(UD, { recursive: true });

const chrome = spawn(CHROME, [
  '--headless=new',
  '--disable-gpu',
  '--no-sandbox',
  `--user-data-dir=${UD}`,
  `--remote-debugging-port=${CDP_PORT}`,
  'about:blank',
], { stdio: 'ignore' });

async function waitForCDP() {
  for (let i = 0; i < 40; i++) {
    try {
      const r = await fetch(`http://127.0.0.1:${CDP_PORT}/json/list`);
      if (r.ok) return await r.json();
    } catch {}
    await new Promise(r => setTimeout(r, 250));
  }
  throw new Error('CDP did not start');
}

const sleep = ms => new Promise(r => setTimeout(r, ms));

try {
  const targets = await waitForCDP();
  const pageTarget = targets.find(t => t.type === 'page');
  const ws = new WebSocket(pageTarget.webSocketDebuggerUrl);
  await new Promise((res, rej) => { ws.onopen = res; ws.onerror = rej; });

  let id = 1;
  const pending = new Map();
  ws.onmessage = ev => {
    const msg = JSON.parse(ev.data);
    if (msg.id && pending.has(msg.id)) {
      const { resolve, reject } = pending.get(msg.id);
      pending.delete(msg.id);
      if (msg.error) reject(new Error(JSON.stringify(msg.error)));
      else resolve(msg.result);
    }
  };
  const send = (method, params = {}) => new Promise((resolve, reject) => {
    const mid = id++;
    pending.set(mid, { resolve, reject });
    ws.send(JSON.stringify({ id: mid, method, params }));
  });

  await send('Page.enable');
  await send('Runtime.enable');
  await send('Page.navigate', { url: URL });
  await sleep(1800);

  const results = [];
  for (const vp of VIEWPORTS) {
    await send('Emulation.setDeviceMetricsOverride', {
      width: vp.width,
      height: vp.height,
      deviceScaleFactor: 1,
      mobile: vp.mobile,
    });
    await sleep(300);

    const evalRes = await send('Runtime.evaluate', {
      returnByValue: true,
      expression: `(() => {
        const doc = document.documentElement;
        const sel = ['.viewer-dock', '.vd-head', '.vd-status', '.vd-tools', '.vd-overlay', '.hdr-in', '#cr-shell'];
        const rects = {};
        for (const s of sel) {
          const el = document.querySelector(s);
          if (!el) continue;
          const r = el.getBoundingClientRect();
          const cs = getComputedStyle(el);
          rects[s] = {
            left: Math.round(r.left),
            right: Math.round(r.right),
            width: Math.round(r.width),
            clientWidth: el.clientWidth,
            scrollWidth: el.scrollWidth,
            overflowX: cs.overflowX,
          };
        }
        return {
          innerWidth: window.innerWidth,
          innerHeight: window.innerHeight,
          clientWidth: doc.clientWidth,
          scrollWidth: doc.scrollWidth,
          overflow: doc.scrollWidth > doc.clientWidth,
          vvWidth: Math.round(window.visualViewport?.width || 0),
          dpr: window.devicePixelRatio,
          rects,
        };
      })()`,
    });
    const m = evalRes.result.value;
    const shot = await send('Page.captureScreenshot', { format: 'png' });
    const file = path.join(OUT_DIR, `${vp.name}.png`);
    fs.writeFileSync(file, Buffer.from(shot.data, 'base64'));
    results.push({ name: vp.name, req: `${vp.width}x${vp.height}`, ...m, bytes: fs.statSync(file).size });
    console.log(`${vp.name}: inner=${m.innerWidth}x${m.innerHeight} scrollW=${m.scrollWidth} clientW=${m.clientWidth} overflow=${m.overflow} bytes=${fs.statSync(file).size}`);
  }

  fs.writeFileSync(path.join(OUT_DIR, 'metrics.json'), JSON.stringify(results, null, 2));
  ws.close();
} finally {
  chrome.kill();
}
