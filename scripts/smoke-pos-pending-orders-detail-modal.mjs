
import { createRequire } from "node:module";
import fs from "node:fs";
import path from "node:path";
import os from "node:os";
import { globSync } from "node:fs";
import { execSync } from "node:child_process";

const API_URL = (process.env.SMOKE_API_URL ?? "").replace(/\/$/, "");
const WEB_URL = (process.env.SMOKE_WEB_URL ?? "").replace(/\/$/, "");
const EVIDENCE_DIR = process.env.SMOKE_EVIDENCE_DIR ?? "evidence";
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
  try {
    const npmRoot = execSync("npm root -g", { encoding: "utf8", stdio: ["ignore", "pipe", "ignore"] }).trim();
    if (npmRoot) {
      for (const hit of globSync(path.join(npmRoot, "@playwright", "*", "node_modules", "playwright-core")))
        candidates.push(hit);
    }
  } catch {  }
  for (const c of candidates) {
    if (fs.existsSync(path.join(c, "package.json"))) return require_(c);
  }
  console.error(
    "playwright-core not found. Install the Playwright CLI (mise use -g npm:playwright, " +
    "or npm i -g @playwright/cli) or set PLAYWRIGHT_CORE_PATH to a playwright-core package directory.",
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


function formatMoney(value) {
  const [int, dec] = Math.abs(value).toFixed(2).split(".");
  const grouped = int.replace(/\B(?=(\d{3})+(?!\d))/g, ".");
  return `${value < 0 ? "-" : ""}$${grouped},${dec}`;
}

function parseMoney(text) {
  const m = String(text).match(/-?\$\s?([\d.]+),(\d{2})/);
  if (!m) return null;
  return Number(`${m[1].replace(/\./g, "")}.${m[2]}`);
}


async function acceptDataTransferConsent(page) {
  const consent = page.getByTestId("data-transfer-consent");
  await consent.waitFor({ state: "attached", timeout: 5_000 }).catch(() => {});
  if (await consent.isVisible()) await consent.check();
}

const isCartUpsertPost = (req) =>
  req.method() === "POST" && req.url().includes("/api/storefront/carts");

async function driveJourney() {
  fs.mkdirSync(EVIDENCE_DIR, { recursive: true });
  const browser = await launchChromium();
  const context = await browser.newContext({ viewport: { width: 1920, height: 1080 } });
  const stamp = Date.now();
  const customerName = `Smoke Pos Detail ${stamp}`;
  const customerEmail = `smoke-pos-detail-${stamp}@example.com`;
  const result = {
    pass: false,
    orderCreatedVisible: false,
    orderPostOk: null,
    orderPostStatus: null,
    order: null,
    signedInAsAdmin: false,
    sidebarCardVisible: false,
    detailModalVisible: false,
    journey: {
      fulfillmentSelectPresent: null,
      fulfillmentSelected: false,
      cashPaymentButtonPresent: null,
      cashPaymentSelected: false,
    },
    modalContent: null,
    backdrop: null,
    panel: null,
    closedAfterBackdropClick: false,
    screenshots: [],
    violations: [],
  };
  try {
    await context.route("**/appsettings.Development.json", (route) =>
      route.fulfill({ status: 200, contentType: "application/json", body: JSON.stringify({ ApiBaseUrl: `${API_URL}/` }) }));

    const page = await context.newPage();
    const timeout = 120_000;
    const optionWait = 15_000;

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

    await page.getByTestId("checkout-customer-name").fill(customerName);
    await page.getByTestId("checkout-customer-email").fill(customerEmail);

    try {
      await page.getByTestId("checkout-fulfillment").waitFor({ state: "visible", timeout: optionWait });
      result.journey.fulfillmentSelectPresent = true;
      await page.getByTestId("checkout-fulfillment").selectOption("Pickup");
      result.journey.fulfillmentSelected = true;
    } catch {
      result.journey.fulfillmentSelectPresent = false;
    }

    try {
      await page.getByTestId("checkout-payment-cash").waitFor({ state: "visible", timeout: optionWait });
      result.journey.cashPaymentButtonPresent = true;
      await page.getByTestId("checkout-payment-cash").click();
      result.journey.cashPaymentSelected = true;
    } catch {
      result.journey.cashPaymentButtonPresent = false;
      result.violations.push("checkout-payment-cash (Efectivo) never became visible for the Pickup order");
    }

    const orderPost = page.waitForResponse(
      (resp) => resp.url().includes("/api/storefront/orders") && resp.request().method() === "POST",
      { timeout });
    await acceptDataTransferConsent(page);
    await page.getByTestId("checkout-confirm").click();
    const orderResponse = await orderPost;
    result.orderPostStatus = orderResponse.status();
    result.orderPostOk = orderResponse.ok();
    if (!result.orderPostOk) {
      result.violations.push(`POST /api/storefront/orders failed: HTTP ${orderResponse.status()}`);
    }
    let orderBody = null;
    try { orderBody = await orderResponse.json(); } catch {  }
    const serverTotal = typeof orderBody?.total === "number" ? orderBody.total : null;
    result.order = {
      id: orderBody?.id ?? null,
      status: orderBody?.status ?? null,
      paymentStatus: orderBody?.paymentStatus ?? null,
      serverTotal,
      serverTotalFormatted: serverTotal === null ? null : formatMoney(serverTotal),
    };
    if (serverTotal === null) {
      result.violations.push("the order POST response did not carry a numeric total (data-match evidence)");
    }

    await page.getByText("Pedido Creado").waitFor({ state: "visible", timeout });
    result.orderCreatedVisible = true;

    const confirmShot = path.join(EVIDENCE_DIR, "storefront-order-created.png");
    await page.screenshot({ path: confirmShot, fullPage: true });
    result.screenshots.push(confirmShot);

    await page.goto(`${WEB_URL}/pos`, { waitUntil: "domcontentloaded", timeout: 60_000 });
    await page.waitForSelector("#loading-screen", { state: "detached", timeout });
    await page.getByTestId("login-username").waitFor({ state: "visible", timeout });
    await page.getByTestId("login-username").fill("admin");
    await page.getByTestId("login-password").fill("admin123");
    await page.getByTestId("login-submit").click();
    await page.locator("#pos-pending-orders-sidebar").waitFor({ state: "visible", timeout });
    result.signedInAsAdmin = true;

    const sidebar = page.locator("#pos-pending-orders-sidebar");
    const card = sidebar.locator("button.w-full").filter({ hasText: customerName });
    await card.waitFor({ state: "visible", timeout });
    result.sidebarCardVisible = true;
    const cardTotalText = (await card.locator("p.font-bold").first().textContent())?.trim() ?? "";

    await card.click();
    const dialog = page.locator('[role="dialog"]');
    await dialog.waitFor({ state: "visible", timeout });
    await dialog.getByText("Detalle del Pedido").waitFor({ state: "visible", timeout });
    result.detailModalVisible = true;

    const scrimLocator = page.locator('div.fixed.inset-0.z-50.bg-on-surface\\/40.backdrop-blur-sm');
    const scrimCount = await scrimLocator.count();
    if (scrimCount !== 1) {
      result.violations.push(`expected exactly one .bg-on-surface/40.backdrop-blur-sm scrim, found ${scrimCount}`);
    }
    const scrim = scrimLocator.first();
    if ((await scrim.locator('[role="dialog"]').count()) !== 1) {
      result.violations.push("the detail dialog is not rendered inside the blurred scrim");
    }
    const scrimStyle = await scrim.evaluate((el) => {
      const cs = getComputedStyle(el);
      return {
        className: el.className,
        backgroundColor: cs.backgroundColor,
        backdropFilter: cs.backdropFilter ?? "",
        webkitBackdropFilter: cs.webkitBackdropFilter ?? "",
      };
    });
    const scrimFilter = `${scrimStyle.backdropFilter} ${scrimStyle.webkitBackdropFilter}`;
    result.backdrop = { ...scrimStyle, count: scrimCount, effectiveBackdropFilter: scrimFilter.trim() };
    if (!scrimFilter.includes("blur")) {
      result.violations.push(`scrim computed backdrop-filter has no blur: "${scrimFilter.trim()}"`);
    }

    const panelStyle = await dialog.evaluate((el) => {
      const cs = getComputedStyle(el);
      const classes = el.className.split(/\s+/);
      return {
        className: el.className,
        hasGlassModal: classes.includes("glass-modal"),
        hasOldSolidSurfaceClass: classes.includes("bg-surface-container-lowest"),
        backdropFilter: cs.backdropFilter ?? "",
        webkitBackdropFilter: cs.webkitBackdropFilter ?? "",
      };
    });
    const panelFilter = `${panelStyle.backdropFilter} ${panelStyle.webkitBackdropFilter}`;
    result.panel = { ...panelStyle, effectiveBackdropFilter: panelFilter.trim() };
    if (!panelStyle.hasGlassModal) {
      result.violations.push(`[role=dialog] lost the glass-modal class: "${panelStyle.className}"`);
    }
    if (panelStyle.hasOldSolidSurfaceClass) {
      result.violations.push(`[role=dialog] still carries the old solid bg-surface-container-lowest: "${panelStyle.className}"`);
    }
    if (!panelFilter.includes("blur(20px)")) {
      result.violations.push(`glass-modal panel computed backdrop-filter is not blur(20px)-based: "${panelFilter.trim()}"`);
    }

    const dialogText = (await dialog.innerText()).replace(/\s+/g, " ");
    const totalSpans = dialog.locator("span.font-bold");
    const totalSpanCount = await totalSpans.count();
    const modalTotalText = totalSpanCount === 1 ? ((await totalSpans.first().textContent())?.trim() ?? "") : "";
    result.modalContent = {
      customerNameVisible: dialogText.includes(customerName),
      customerEmailVisible: dialogText.includes(customerEmail),
      cashBadgeVisible: await dialog.getByTestId("order-cash-badge").isVisible(),
      cardTotalText,
      modalTotalText,
    };
    if (!result.modalContent.customerNameVisible) {
      result.violations.push(`the modal does not show the created order's customer name ("${customerName}")`);
    }
    if (!result.modalContent.customerEmailVisible) {
      result.violations.push(`the modal does not show the created order's customer email ("${customerEmail}")`);
    }
    if (!result.modalContent.cashBadgeVisible) {
      result.violations.push("the modal does not show the Efectivo badge of the Cash order it displays");
    }
    if (totalSpanCount !== 1) {
      result.violations.push(`expected exactly one Total amount span.font-bold in the dialog, found ${totalSpanCount}`);
    }
    if (!cardTotalText) {
      result.violations.push("the sidebar card did not render a Total amount for the order");
    }
    if (modalTotalText !== cardTotalText) {
      result.violations.push(`modal total ("${modalTotalText}") differs from the sidebar card total ("${cardTotalText}")`);
    }
    if (serverTotal !== null && cardTotalText) {
      const cardTotal = parseMoney(cardTotalText);
      if (cardTotal === null || Math.abs(cardTotal - serverTotal) >= 0.005) {
        result.violations.push(
          `sidebar card total ("${cardTotalText}") does not match the server total (${serverTotal})`);
      }
    }

    const openShot = path.join(EVIDENCE_DIR, "pos-order-detail-modal-open.png");
    await page.screenshot({ path: openShot });
    result.screenshots.push(openShot);

    await scrim.click({ position: { x: 12, y: 12 } });
    await dialog.waitFor({ state: "detached", timeout });
    result.closedAfterBackdropClick = (await dialog.count()) === 0;
    if (!result.closedAfterBackdropClick) {
      result.violations.push("the detail dialog is still in the DOM after the scrim click");
    }
    await page.waitForTimeout(250);
    const closedShot = path.join(EVIDENCE_DIR, "pos-order-detail-modal-closed.png");
    await page.screenshot({ path: closedShot });
    result.screenshots.push(closedShot);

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
  console.log(JSON.stringify({ pass: false, error: String(err?.message ?? err), screenshots: [] }, null, 2));
  console.log("SMOKE FAIL");
  process.exit(1);
}
