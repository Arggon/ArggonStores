
import { createRequire } from "node:module";
import fs from "node:fs";
import path from "node:path";
import os from "node:os";
import { globSync } from "node:fs";

const API_URL = (process.env.SMOKE_API_URL ?? "").replace(/\/$/, "");
const WEB_URL = (process.env.SMOKE_WEB_URL ?? "").replace(/\/$/, "");
const EVIDENCE_DIR = process.env.SMOKE_EVIDENCE_DIR ?? "evidence";
const MAX_CART_UPSERTS = Number(process.env.MAX_CART_UPSERTS ?? "1");
const STORE_SUBDOMAIN = "principal";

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

const { chromium } = resolvePlaywrightCore();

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


async function acceptDataTransferConsent(page) {
  const consent = page.getByTestId("data-transfer-consent");
  await consent.waitFor({ state: "attached", timeout: 5_000 }).catch(() => {});
  if (await consent.isVisible()) await consent.check();
}

const isCartUpsertPost = (req) =>
  req.method() === "POST" && req.url().includes("/api/storefront/carts");
const isOrderPost = (req) =>
  req.method() === "POST" && req.url().includes("/api/storefront/orders");

function instrument(page) {
  const upserts = [];
  let pendingUpserts = 0;
  let pendingAtOrderPost = null;
  let orderPostObserved = false;
  let orderPostStatus = null;

  page.on("request", (req) => {
    if (isCartUpsertPost(req)) {
      pendingUpserts += 1;
      upserts.push({ url: req.url(), startedAt: Date.now(), finishedAt: null, failed: false });
    }
    if (isOrderPost(req)) {
      orderPostObserved = true;
      pendingAtOrderPost = pendingUpserts;
    }
  });
  page.on("response", (resp) => {
    if (isOrderPost(resp.request())) orderPostStatus = resp.status();
  });
  const settle = (req, failed) => {
    if (!isCartUpsertPost(req)) return;
    pendingUpserts = Math.max(0, pendingUpserts - 1);
    const entry = [...upserts].reverse().find((u) => u.finishedAt === null && u.failed === false);
    if (entry) {
      entry.finishedAt = Date.now();
      entry.failed = failed;
    }
  };
  page.on("requestfinished", (req) => settle(req, false));
  page.on("requestfailed", (req) => settle(req, true));

  return {
    upserts,
    get pendingUpserts() { return pendingUpserts; },
    get pendingAtOrderPost() { return pendingAtOrderPost; },
    get orderPostObserved() { return orderPostObserved; },
    get orderPostStatus() { return orderPostStatus; },
  };
}


async function driveJourney() {
  fs.mkdirSync(EVIDENCE_DIR, { recursive: true });
  const browser = await launchChromium();
  const context = await browser.newContext({ viewport: { width: 1920, height: 1080 } });
  const result = {
    pass: false,
    upsertCount: null,
    upserts: [],
    pendingUpsertsAtOrderPost: null,
    orderPostOk: null,
    orderPostStatus: null,
    orderCreatedVisible: false,
    registered: false,
    screenshots: [],
    maxCartUpserts: MAX_CART_UPSERTS,
    violations: [],
  };
  try {
    await context.route("**/appsettings.Development.json", (route) =>
      route.fulfill({ status: 200, contentType: "application/json", body: JSON.stringify({ ApiBaseUrl: `${API_URL}/` }) }));

    const page = await context.newPage();
    const net = instrument(page);
    const timeout = 120_000;

    await page.goto(`${WEB_URL}/account/register`, { waitUntil: "domcontentloaded", timeout: 60_000 });
    await page.waitForSelector("#loading-screen", { state: "detached", timeout });
    await page.getByTestId("account-register-name").fill("Smoke Shopper");
    await page.getByTestId("account-register-email").fill(`smoke-cart-sync-${Date.now()}@example.com`);
    await page.getByTestId("account-register-password").fill("Passw0rd1!");
    await page.getByTestId("account-register-password-confirm").fill("Passw0rd1!");
    await acceptDataTransferConsent(page);
    await page.getByTestId("account-register-submit").click();
    await page.getByTestId("account-profile-page").waitFor({ state: "visible", timeout });
    result.registered = true;

    await page.goto(`${WEB_URL}/storefront/${STORE_SUBDOMAIN}`, { waitUntil: "domcontentloaded", timeout: 60_000 });
    await page.waitForSelector("#loading-screen", { state: "detached", timeout });

    const productCard = page.locator('article[data-testid^="storefront-product-"]').first();
    await productCard.waitFor({ state: "visible", timeout });
    const addTestId = await productCard.getAttribute("data-testid");
    const productId = addTestId.slice("storefront-product-".length);
    const addUpsertSeen = new Promise((resolve) => {
      const onResponse = (resp) => {
        if (isCartUpsertPost(resp.request())) {
          page.off("response", onResponse);
          resolve();
        }
      };
      page.on("response", onResponse);
    });
    await page.getByTestId(`storefront-add-${productId}`).click();
    await addUpsertSeen;

    await page.getByTestId("checkout-open").click();
    await page.getByTestId("checkout-form").waitFor({ state: "visible", timeout });
    await page.getByTestId("address-selector").waitFor({ state: "visible", timeout });

    await page.getByTestId("checkout-customer-name").fill("Smoke Shopper");
    await page.getByTestId("checkout-customer-email").fill(`smoke-cart-sync-${Date.now()}@example.com`);
    await page.getByTestId("checkout-fulfillment").selectOption("Pickup");
    await acceptDataTransferConsent(page);

    await page.getByTestId("checkout-confirm").click();
    await page.getByText("Pedido Creado").waitFor({ state: "visible", timeout });
    result.orderCreatedVisible = true;

    const orderOk = net.orderPostObserved && net.orderPostStatus !== null && net.orderPostStatus < 400;
    result.orderPostStatus = net.orderPostStatus;
    result.orderPostOk = orderOk;
    result.upsertCount = net.upserts.length;
    result.upserts = net.upserts;
    result.pendingUpsertsAtOrderPost = net.pendingAtOrderPost;

    const shot = path.join(EVIDENCE_DIR, "storefront-checkout-confirmation.png");
    await page.screenshot({ path: shot, fullPage: true });
    result.screenshots.push(shot);

    if (result.upsertCount > MAX_CART_UPSERTS) {
      result.violations.push(
        `cart upserts for one add-to-checkout journey: ${result.upsertCount} > budget ${MAX_CART_UPSERTS}`);
    }
    if (result.pendingUpsertsAtOrderPost !== 0) {
      result.violations.push(
        `cart upserts still in flight when the order POST left the browser: ${result.pendingUpsertsAtOrderPost}`);
    }
    if (!result.orderPostOk) {
      result.violations.push("order POST was not observed/completed");
    }

    result.pass = result.violations.length === 0;
  } catch (err) {
    try {
      const page = context.pages()[0];
      if (page) {
        const shot = path.join(EVIDENCE_DIR, "smoke-failure.png");
        await page.screenshot({ path: shot, fullPage: true }).catch(() => {});
        result.screenshots.push(shot);
        result.failurePageText = (await page.innerText("body").catch(() => "")).replace(/\s+/g, " ").slice(0, 600);
        result.failureUrl = page.url();
      }
    } catch {  }
    throw err;
  } finally {
    await context.close().catch(() => {});
    await browser.close().catch(() => {});
  }
  return result;
}


try {
  const result = await driveJourney();
  console.log(JSON.stringify(result, null, 2));
  console.log(result.pass ? "SMOKE PASS" : "SMOKE FAIL");
  process.exit(result.pass ? 0 : 1);
} catch (err) {
  console.error(`[smoke] FAILED: ${err?.stack ?? err}`);
  console.log(JSON.stringify({ pass: false, error: String(err?.message ?? err), upsertCount: null, screenshots: [] }, null, 2));
  console.log("SMOKE FAIL");
  process.exit(1);
}
