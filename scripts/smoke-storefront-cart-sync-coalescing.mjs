// smoke-storefront-cart-sync-coalescing.mjs
//
// Browser driver for scripts/smoke-storefront-cart-sync-coalescing.sh: drives the
// signed-in storefront journey that produced the 4-upserts-per-add CI evidence
// (register via the UI form, fresh load of /storefront/principal, ONE add click,
// checkout form, Pickup, confirm) and asserts the cart-sync coalescing contract
// (task-coalesce-storefront-cart-sync-upserts-on-add):
//   - at most MAX_CART_UPSERTS cart upserts (POST /api/storefront/carts) for the
//     whole add-to-checkout journey (default 1: the add's own sync),
//   - NO cart upsert still in flight when the order POST left the browser
//     (the race behind bug-storefront-order-post-500-races-cart-upsert-xmin-delete),
//   - the order completes ("Pedido Creado" renders).
//
// Expects a running stack (the .sh boots an isolated one):
//   SMOKE_API_URL   e.g. http://localhost:15401  (API base, no trailing slash)
//   SMOKE_WEB_URL   e.g. http://localhost:18401  (Blazor WASM base)
//   SMOKE_EVIDENCE_DIR                   where screenshots are written
//   MAX_CART_UPSERTS                     upsert budget asserted (default 1)
// Optional:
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
const MAX_CART_UPSERTS = Number(process.env.MAX_CART_UPSERTS ?? "1");
const STORE_SUBDOMAIN = "principal";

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

const { chromium } = resolvePlaywrightCore();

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

// ── network instrumentation ───────────────────────────────────────────────────

const isCartUpsertPost = (req) =>
  req.method() === "POST" && req.url().includes("/api/storefront/carts");
const isOrderPost = (req) =>
  req.method() === "POST" && req.url().includes("/api/storefront/orders");

// Tracks every cart upsert with its lifecycle so the driver can assert both the
// budget (count) and the race invariant (none in flight when the order POST
// leaves). requestfinished fires when the response body is fully received — the
// conservative "no longer being processed" marker.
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

// ── browser journey ───────────────────────────────────────────────────────────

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
    // The static appsettings.Development.json hardcodes http://localhost:5000/;
    // serve the isolated stack's API instead (same seam as the E2E fixture's
    // ConfigureApiBaseUrlAsync).
    await context.route("**/appsettings.Development.json", (route) =>
      route.fulfill({ status: 200, contentType: "application/json", body: JSON.stringify({ ApiBaseUrl: `${API_URL}/` }) }));

    const page = await context.newPage();
    const net = instrument(page);
    const timeout = 120_000;

    // Register through the UI exactly like the CI flow the evidence came from
    // (StorefrontSignedInCheckoutTests.RegisterCustomerAsync): registration
    // authenticates the shopper and lands on the profile page.
    await page.goto(`${WEB_URL}/account/register`, { waitUntil: "domcontentloaded", timeout: 60_000 });
    await page.waitForSelector("#loading-screen", { state: "detached", timeout });
    await page.getByTestId("account-register-name").fill("Smoke Shopper");
    await page.getByTestId("account-register-email").fill(`smoke-cart-sync-${Date.now()}@example.com`);
    await page.getByTestId("account-register-password").fill("Passw0rd1!");
    await page.getByTestId("account-register-password-confirm").fill("Passw0rd1!");
    await page.getByTestId("account-register-submit").click();
    await page.getByTestId("account-profile-page").waitFor({ state: "visible", timeout });
    result.registered = true;

    // Fresh document load: the customer session restores from the refresh
    // cookie/localStorage, exactly like the reported repro.
    await page.goto(`${WEB_URL}/storefront/${STORE_SUBDOMAIN}`, { waitUntil: "domcontentloaded", timeout: 60_000 });
    await page.waitForSelector("#loading-screen", { state: "detached", timeout });

    // ONE add click on the first product card (same anchor as the E2E).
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
    // The add's own upsert must complete before the journey continues (the
    // mutation sync is awaited client-side; this just observes it).
    await addUpsertSeen;

    await page.getByTestId("checkout-open").click();
    await page.getByTestId("checkout-form").waitFor({ state: "visible", timeout });
    // Customer-linked checkout signal (same as the E2E: the address selector
    // only renders for an authenticated customer session).
    await page.getByTestId("address-selector").waitFor({ state: "visible", timeout });

    await page.getByTestId("checkout-customer-name").fill("Smoke Shopper");
    await page.getByTestId("checkout-customer-email").fill(`smoke-cart-sync-${Date.now()}@example.com`);
    // Pickup keeps the flow free of shipping-address requirements.
    await page.getByTestId("checkout-fulfillment").selectOption("Pickup");

    await page.getByTestId("checkout-confirm").click();
    await page.getByText("Pedido Creado").waitFor({ state: "visible", timeout });
    result.orderCreatedVisible = true;

    const orderOk = net.orderPostObserved && net.orderPostStatus !== null && net.orderPostStatus < 400;
    result.orderPostStatus = net.orderPostStatus;
    result.orderPostOk = orderOk;
    result.upsertCount = net.upserts.length;
    result.upserts = net.upserts;
    result.pendingUpsertsAtOrderPost = net.pendingAtOrderPost;

    // Durable evidence: confirmation screen + the journey log.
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
    // Failure diagnostics: the page state at the failure is the only record of
    // WHAT the journey hit (validation copy, an API error banner, a stalled boot).
    try {
      const page = context.pages()[0];
      if (page) {
        const shot = path.join(EVIDENCE_DIR, "smoke-failure.png");
        await page.screenshot({ path: shot, fullPage: true }).catch(() => {});
        result.screenshots.push(shot);
        result.failurePageText = (await page.innerText("body").catch(() => "")).replace(/\s+/g, " ").slice(0, 600);
        result.failureUrl = page.url();
      }
    } catch { /* diagnostics are best-effort */ }
    throw err;
  } finally {
    await context.close().catch(() => {});
    await browser.close().catch(() => {});
  }
  return result;
}

// ── main ──────────────────────────────────────────────────────────────────────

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
