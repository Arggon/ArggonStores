// smoke-dashboard-stock-alerts.mjs
//
// Browser + API driver for scripts/smoke-dashboard-stock-alerts.sh: seeds one
// out-of-stock and one low-stock product through the API, then drives the
// manager dashboard (/inventory) in headless Chromium and asserts the
// post-PR-#613 alignment (text-start) on the two stock-alert tables
// ("Sin Stock", "Stock Bajo") — including their BODY ROWS, the coverage gap
// that smoke left behind (it only saw the empty state on a fresh database).
//
// Expects a running stack (the .sh boots an isolated one):
//   SMOKE_API_URL   e.g. http://localhost:15401  (API base, no trailing slash)
//   SMOKE_WEB_URL   e.g. http://localhost:18401  (Blazor WASM base)
//   SMOKE_EVIDENCE_DIR                   where screenshots are written
// Optional:
//   SMOKE_USERNAME / SMOKE_PASSWORD      seed manager login (default admin/admin123)
//   PLAYWRIGHT_CORE_PATH                 playwright-core package dir override
//   PLAYWRIGHT_CHROMIUM_PATH             chromium executable override
//
// Prints a JSON summary as its LAST stdout line; exit 0 = PASS, 1 = FAIL.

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

// ── playwright-core resolution ────────────────────────────────────────────────
// The repo carries no node_modules for browser automation; reuse the machine's
// global Playwright CLI install (the same one the manual "playwright cli" smoke
// convention uses). PLAYWRIGHT_CORE_PATH overrides for other machines.

function resolvePlaywrightCore() {
  const candidates = [];
  if (process.env.PLAYWRIGHT_CORE_PATH) candidates.push(process.env.PLAYWRIGHT_CORE_PATH);
  const miseRoot = path.join(os.homedir(), ".local/share/mise/installs/node");
  try {
    for (const hit of globSync(path.join(miseRoot, "*/lib/node_modules/@playwright/cli/node_modules/playwright-core")))
      candidates.push(hit);
  } catch { /* glob unavailable */ }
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
    return await chromium.launch({ headless: true }); // registry lookup (ms-playwright cache)
  } catch (err) {
    // Registry/revision mismatch: fall back to the newest cached chromium build.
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
    } catch { /* no cache dir */ }
    if (!newest) throw err;
    console.error(`[smoke] chromium registry launch failed (${String(err).split("\n")[0]}); falling back to ${newest}`);
    return chromium.launch({ headless: true, executablePath: newest });
  }
}

// ── API seeding ───────────────────────────────────────────────────────────────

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

  // Open the cash shift like the E2E fixture does (fresh DBs have none; the
  // dashboard does not need it, but the manager session stays comparable).
  const shift = await api.get("/api/cash/current-shift", { headers: auth });
  if (shift.status() === 204 || shift.status() === 404) { // 204 = no open shift (#693)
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
  // Products.Barcode carries a unique index (IX_Products_Barcode): the suffix
  // must differ per product — pass the bucket key explicitly (the name ends in
  // the stamp, so name-matching would silently collide).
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

  // A product is created with StoreInventory stock 0 for the caller's store —
  // already the "Sin Stock" bucket (Dashboard.razor: CurrentStock == 0).
  const sinResp = await create("sin");
  await expectOk(sinResp, "POST /api/products (Sin Stock)");
  const sinStock = { name: makeProduct("sin").name, id: (await sinResp.json()).id };
  const bajoResp = await create("bajo");
  await expectOk(bajoResp, "POST /api/products (Stock Bajo)");
  const stockBajo = { name: makeProduct("bajo").name, id: (await bajoResp.json()).id };

  // Raise one product into the low-stock bucket: the alert query takes
  // StoreInventory rows with Stock < 10 (DashboardRepository), and the page
  // splits CurrentStock > 0 into "Stock Bajo".
  await expectOk(
    await api.put(`/api/stores/${storeId}/inventory/${stockBajo.id}`,
      { headers: auth, data: { stock: 5, minStock: 3 } }),
    `PUT /api/stores/{storeId}/inventory/${stockBajo.id}`,
  );

  // Fail fast on the API side before any browser work: both products must be
  // reported as critical stock alerts with the expected stock.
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

// ── Browser assertions ────────────────────────────────────────────────────────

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
    // The WASM app restores its session from pos_refresh_token planted BEFORE
    // boot (same mechanism as the E2E suite's SignInViaApiAsync).
    await context.addInitScript((token) => {
      if (!localStorage.getItem("pos_refresh_token")) {
        localStorage.setItem("pos_refresh_token", token);
      }
    }, login.refreshToken);

    // The static appsettings.Development.json hardcodes http://localhost:5000/;
    // serve the isolated stack's API instead (same seam as the E2E fixture's
    // ConfigureApiBaseUrlAsync).
    await context.route("**/appsettings.Development.json", (route) =>
      route.fulfill({ status: 200, contentType: "application/json", body: JSON.stringify({ ApiBaseUrl: `${API_URL}/` }) }));

    const page = await context.newPage();

    await page.goto(`${WEB_URL}/inventory`, { waitUntil: "domcontentloaded", timeout: 60_000 });
    await page.waitForSelector("#loading-screen", { state: "detached", timeout: 120_000 });

    // Both alert sections must render with BODY ROWS — the whole point of this
    // smoke (the PR #613 smoke only ever saw the empty state). Anchor on each
    // section heading and take the sibling table container: only the "Sin
    // Stock" section carries a border-b class, so a class anchor would miss
    // "Stock Bajo" (Dashboard.razor). The desktop table is `hidden lg:block`;
    // the 1920px viewport keeps it the visible one.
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

    // Durable evidence: full dashboard plus each alert table cropped.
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

// ── main ──────────────────────────────────────────────────────────────────────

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
