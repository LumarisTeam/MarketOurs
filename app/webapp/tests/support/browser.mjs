// 本机已有的 Chrome 与 playwright-core；不下载任何依赖。独立临时配置目录，除本机外的域名全部不可解析。
import { createServer } from 'node:http';
import { existsSync, readdirSync } from 'node:fs';
import { mkdir, mkdtemp, readFile, rm } from 'node:fs/promises';
import { homedir, tmpdir } from 'node:os';
import { extname, join } from 'node:path';
import { createRequire } from 'node:module';
import { pathToFileURL } from 'node:url';

const CHROME = ['/Applications/Google Chrome.app/Contents/MacOS/Google Chrome', '/usr/bin/google-chrome', '/usr/bin/chromium'].find(existsSync);
const root = join(import.meta.dirname, '../..');

function findPlaywright() {
  const cache = join(homedir(), '.npm/_npx');
  const roots = [root, ...(existsSync(cache) ? readdirSync(cache).map((d) => join(cache, d)) : [])];
  for (const dir of roots) {
    try { return createRequire(join(dir, 'x.js')).resolve('playwright-core'); } catch { /* 下一个 */ }
  }
}
const playwright = findPlaywright();
export const unavailable = !CHROME ? '本机没有 Chrome' : !playwright ? '本机没有 playwright-core' : false;

/** 旧版 Service Worker 的行为：缓存接口响应与图片。 */
const OLD_WORKER = `
self.addEventListener('install', () => self.skipWaiting());
self.addEventListener('activate', (e) => e.waitUntil(self.clients.claim()));
self.addEventListener('fetch', () => {});
`;
const TYPES = { '.html': 'text/html', '.js': 'text/javascript', '.css': 'text/css', '.json': 'application/json', '.webmanifest': 'application/manifest+json', '.png': 'image/png', '.woff2': 'font/woff2', '.svg': 'image/svg+xml' };

/** 以模拟接口地址构建真实生产包。envDir 指向空目录，不读取任何 .env。 */
export async function buildSite(apiUrl) {
  const temp = await mkdtemp(join(tmpdir(), 'mo-web-'));
  const out = join(temp, 'site'), env = join(temp, 'env');
  await mkdir(env);
  process.env.VITE_API_URL = apiUrl;
  const { build } = await import('vite');
  await build({ root, configFile: join(root, 'vite.config.ts'), envDir: env, logLevel: 'error', build: { outDir: out, emptyOutDir: true } });
  const site = { oldWorker: false };
  const server = createServer(async (req, res) => {
    const path = new URL(req.url, 'http://x').pathname;
    if (path === '/sw.js' && site.oldWorker) return void res.writeHead(200, { 'Content-Type': 'text/javascript', 'Cache-Control': 'no-store' }).end(OLD_WORKER);
    const file = join(out, path);
    const found = extname(path) && file.startsWith(out) && existsSync(file);
    if (extname(path) && !found) return void res.writeHead(404).end();
    res.writeHead(200, { 'Content-Type': TYPES[found ? extname(path) : '.html'] ?? 'application/octet-stream', 'Cache-Control': 'no-store' }).end(await readFile(found ? file : join(out, 'index.html')));
  });
  await new Promise((done) => server.listen(0, '127.0.0.1', done));
  site.url = `http://localhost:${server.address().port}`;
  site.stop = async () => {
    server.closeAllConnections();
    await new Promise((done) => server.close(done));
    await rm(temp, { recursive: true, force: true });
  };
  return site;
}

/** 一个 Chrome 进程；每次 profile() 都是互不共享存储的全新用户环境。 */
export async function openBrowser() {
  const { chromium } = await import(pathToFileURL(playwright).href).then((m) => m.default ?? m);
  const browser = await chromium.launch({
    executablePath: CHROME, headless: true,
    args: ['--host-resolver-rules=MAP * ~NOTFOUND , EXCLUDE localhost', '--disable-background-networking', '--no-first-run', '--disable-component-update'],
  });
  const external = new Set();
  return {
    external,
    async profile() {
      const context = await browser.newContext({ locale: 'zh-CN', viewport: { width: 1280, height: 900 } });
      context.setDefaultTimeout(8_000);
      context.on('request', (request) => {
        const url = new URL(request.url());
        if (/^https?:$/.test(url.protocol) && url.hostname !== 'localhost') external.add(url.origin);
      });
      return context;
    },
    close: () => browser.close(),
  };
}
