



















import { createRequire } from "node:module";
import fs from "node:fs";
import path from "node:path";
import os from "node:os";
import { globSync } from "node:fs";

const API_URL = (process.env.SMOKE_API_URL ?? "").replace(/\/$/, "");
const WEB_URL = (process.env.SMOKE_WEB_URL ?? "").replace(/\/$/, "");
const EVIDENCE_DIR = process.env.SMOKE_EVIDENCE_DIR ?? "evidence";
const USERNAME = process.env.SMOKE_USERNAME ?? "admin";
const PASSWORD = process.env.SMOKE_PASSWORD ?? "admin123";

if (!API_URL || !WEB_URL) {
  console.error("SMOKE_API_URL and SMOKE_WEB_URL are required");
  process.exit(1);
}






function resolvePlaywrightCore() {
  const candidates = [];
  if (process.env.PLAYWRIGHT_CORE_PATH) candidates.push(process.env.PLAYWRIGHT_CORE_PATH);
  const miseRoot = path.join(os.homedir(), ".local/share/mise/installs/node");
  try {
    for (const hit of globSync(path.join(miseRoot, "*/lib/node_modules/@playwright/cli/node_modules/playwright-core")))
      candidates.push(hit);
  } catch {  }
  for (const c of candidates) {
    if (fs.existsSync(path.join(c, "package.json"))) return require_(c);
  }
  console.error(
    "playwright-core not found. Install the Playwright CLI (mise use -g npm:playwright) " +
    "or set PLAYWRIGHT_CORE_PATH to a playwright-core package directory.",
  );
  process.exit(1);
}

function require_(pkgDir) {
  const req = createRequire(path.join(pkgDir, "package.json"));
  return req(pkgDir);
}

const { chromium, request } = resolvePlaywrightCore();

async function launchChromium() {
  if (process.env.PLAYWRIGHT_CHROMIUM_PATH) {
    return chromium.launch({ headless: true, executablePath: process.env.PLAYWRIGHT_CHROMIUM_PATH });
  }
  try {
    return await chromium.launch({ headless: true }); 
  } catch (err) {
    
    const cache = path.join(os.homedir(), ".cache/ms-playwright");
    let newest = null;
    try {
      const dirs = fs.readdirSync(cache)
        .filter((d) => /^chromium-\d+$/.test(d))
        .sort((a, b) => Number(b.split("-")[1]) - Number(a.split("-")[1]));
      for (const dir of dirs) {
        for (const sub of ["chrome-linux64/chrome", "chrome-linux/chrome", "chrome-linux/headless_shell"]) {
          const exe = path.join(cache, dir, sub);
          if (fs.existsSync(exe)) { newest = exe; break; }
        }
        if (newest) break;
      }
    } catch {  }
    if (!newest) throw err;
    console.error(`[smoke] chromium registry launch failed (${String(err).split("\n")[0]}); falling back to ${newest}`);
    return chromium.launch({ headless: true, executablePath: newest });
  }
}



async function expectOk(resp, what) {
  if (!resp.ok()) {
    const body = await resp.text().catch(() => "");
    throw new Error(`${what} failed with ${resp.status()}: ${body.slice(0, 400)}`);
  }
  return resp;
}

async function seedAndVerify() {
  const api = await request.newContext({ baseURL: API_URL, timeout: 30_000 });

  const loginResp = await expectOk(
    await api.post("/api/auth/login", { data: { username: USERNAME, password: PASSWORD } }),
    "POST /api/auth/login",
  );
  const login = await loginResp.json();
  const auth = { Authorization: `Bearer ${login.accessToken}` };
  const storeId = login.user?.storeId;
  if (!storeId) throw new Error("Login response carried no user.storeId");

  
  
  const shift = await api.get("/api/cash/current-shift", { headers: auth });
  if (shift.status() === 204 || shift.status() === 404) { 
    await expectOk(
      await api.post("/api/cash/start-shift", { headers: auth, data: { openingBalance: 0 } }),
      "POST /api/cash/start-shift",
    );
  } else {
    await expectOk(shift, "GET /api/cash/current-shift");
  }

  const catsResp = await expectOk(await api.get("/api/categories", { headers: auth }), "GET /api/categories");
  const categories = await catsResp.json();
  if (!Array.isArray(categories) || categories.length === 0) throw new Error("No seeded categories found");
  const categoryId = categories[0].id;

  const stamp = Date.now();
  
  
  
  const makeProduct = (kind) => ({
    barcode: `SMOKE${stamp}${kind}`,
    name: kind === "bajo"
      ? `SMOKE Stock Bajo ${stamp}`
      : `SMOKE Sin Stock ${stamp}`,
    description: "Seeded by scripts/smoke-dashboard-stock-alerts.sh",
    price: 10.5,
    unitType: "Unit",
    taxRate: 0.21,
    categoryId,
  });

  const create = (kind) => api.post("/api/products", { headers: auth, data: makeProduct(kind) });

  
  
  const sinResp = await create("sin");
  await expectOk(sinResp, "POST /api/products (Sin Stock)");
  const sinStock = { name: makeProduct("sin").name, id: (await sinResp.json()).id };
  const bajoResp = await create("bajo");
  await expectOk(bajoResp, "POST /api/products (Stock Bajo)");
  const stockBajo = { name: makeProduct("bajo").name, id: (await bajoResp.json()).id };

  
  
  
  await expectOk(
    await api.put(`/api/stores/${storeId}/inventory/${stockBajo.id}`,
      { headers: auth, data: { stock: 5, minStock: 3 } }),
    `PUT /api/stores/{storeId}/inventory/${stockBajo.id}`,
  );

  
  
  const statsResp = await expectOk(
    await api.get("/api/dashboard/stats", { headers: auth }),
    "GET /api/dashboard/stats",
  );
  const stats = await statsResp.json();
  const alerts = stats.criticalStockAlerts ?? [];
  const sinAlert = alerts.find((a) => a.productId === sinStock.id);
  const bajoAlert = alerts.find((a) => a.productId === stockBajo.id);
  if (!sinAlert || sinAlert.currentStock !== 0)
    throw new Error(`Seeded out-of-stock product missing from /api/dashboard/stats alerts: ${JSON.stringify({ sinAlert })}`);
  if (!bajoAlert || bajoAlert.currentStock !== 5)
    throw new Error(`Seeded low-stock product missing from /api/dashboard/stats alerts: ${JSON.stringify({ bajoAlert })}`);

  await api.dispose();
  return { login, sinStock, stockBajo, alertsTotal: alerts.length };
}



async function driveBrowser({ login, sinStock, stockBajo }) {
  fs.mkdirSync(EVIDENCE_DIR, { recursive: true });
  const browser = await launchChromium();
  const context = await browser.newContext({ viewport: { width: 1920, height: 1080 } });
  const result = {
    pass: false,
    nonStartVisible: [],
    tables: {},
    screenshots: [],
    seededProducts: { sinStock: sinStock.name, stockBajo: stockBajo.name },
  };
  try {
    
    
    await context.addInitScript((token) => {
      if (!localStorage.getItem("pos_refresh_token")) {
        localStorage.setItem("pos_refresh_token", token);
      }
    }, login.refreshToken);

    
    
    
    await context.route("**/appsettings.Development.json", (route) =>
      route.fulfill({ status: 200, contentType: "application/json", body: JSON.stringify({ ApiBaseUrl: `${API_URL}/` }) }));

    const page = await context.newPage();

    await page.goto(`${WEB_URL}/inventory`, { waitUntil: "domcontentloaded", timeout: 60_000 });
    await page.waitForSelector("#loading-screen", { state: "detached", timeout: 120_000 });

    
    
    
    
    
    
    const tableFor = (heading) =>
      page
        .locator("h3", { hasText: heading })
        .locator("xpath=ancestor::div[1]/following-sibling::div[1]//table");
    const tables = {
      "Sin Stock": tableFor("Sin Stock"),
      "Stock Bajo": tableFor("Stock Bajo"),
    };
    for (const [label, table] of Object.entries(tables)) {
      await table.waitFor({ state: "visible", timeout: 60_000 });
      await table.locator("tbody tr").first().waitFor({ state: "visible", timeout: 30_000 });
    }

    for (const [label, table] of Object.entries(tables)) {
      const cells = await table.locator("th, td").evaluateAll((els) =>
        els.map((el) => ({
          tag: el.tagName.toLowerCase(),
          text: (el.innerText || "").trim().replace(/\s+/g, " ").slice(0, 60),
          visible: !!(el.offsetParent || el.getClientRects().length),
          textAlign: getComputedStyle(el).textAlign,
        })));
      const visible = cells.filter((c) => c.visible);
      const violations = visible
        .filter((c) => c.textAlign !== "start")
        .map((c) => ({ table: label, ...c }));
      result.nonStartVisible.push(...violations);
      result.tables[label] = {
        thVisible: visible.filter((c) => c.tag === "th").length,
        tdVisible: visible.filter((c) => c.tag === "td").length,
        bodyRows: await table.locator("tbody tr").count(),
        firstRowText: (await table.locator("tbody tr").first().innerText()).replace(/\s+/g, " ").slice(0, 120),
        allVisibleStart: violations.length === 0,
      };
    }

    
    const fullShot = path.join(EVIDENCE_DIR, "dashboard-stock-alerts-full.png");
    await page.screenshot({ path: fullShot, fullPage: true });
    result.screenshots.push(fullShot);
    for (const [label, file] of [["Sin Stock", "sin-stock-table.png"], ["Stock Bajo", "stock-bajo-table.png"]]) {
      const shot = path.join(EVIDENCE_DIR, file);
      await tables[label].screenshot({ path: shot });
      result.screenshots.push(shot);
    }

    result.pass =
      result.nonStartVisible.length === 0 &&
      result.tables["Sin Stock"]?.bodyRows > 0 &&
      result.tables["Stock Bajo"]?.bodyRows > 0;
  } finally {
    await context.close().catch(() => {});
    await browser.close().catch(() => {});
  }
  return result;
}



try {
  const seeded = await seedAndVerify();
  console.error(`[smoke] seeded: ${JSON.stringify(seeded.sinStock)} / ${JSON.stringify(seeded.stockBajo)} (alerts total: ${seeded.alertsTotal})`);
  const result = await driveBrowser(seeded);
  console.log(JSON.stringify(result, null, 2));
  console.log(result.pass ? "SMOKE PASS" : "SMOKE FAIL");
  process.exit(result.pass ? 0 : 1);
} catch (err) {
  console.error(`[smoke] FAILED: ${err?.stack ?? err}`);
  console.log(JSON.stringify({ pass: false, error: String(err?.message ?? err), nonStartVisible: null, screenshots: [] }, null, 2));
  console.log("SMOKE FAIL");
  process.exit(1);
}
