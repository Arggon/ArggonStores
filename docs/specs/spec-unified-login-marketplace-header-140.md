---
spec_id: unified-login-marketplace-header-140
title: Unified Login and Marketplace Header
status: implemented
created: 2026-09-19
---

# Spec: Unified Login and Marketplace Header (unified-login-marketplace-header-140)

## Purpose

The app grew two separate sign-in experiences: `/login` for POS staff (administrators, managers, cashiers) and `/account/login` for customers (shoppers). A visitor landing on either page had to already know which kind of account they hold, the public header's "Iniciar Sesión" link sent shoppers to the staff page, and a signed-in POS worker browsing `/marketplace` still saw "Iniciar Sesión" as if they were anonymous. This capability defines one sign-in surface for every role and makes the public header reflect whichever session is actually active. Scope: the unified sign-in page, the redirect of the retired customer sign-in URL, and the contextual (staff / customer / anonymous) public header. Out of scope: the identity backends themselves (staff authentication is owned by `spec-token-manager-130` / `spec-refresh-tokens-089`, customer accounts and session transport by `spec-customer-accounts-041` / `spec-customer-session-044`).

### Design decision: one page, two identity backends, sequential attempt (not merged backends)

"Unified" deliberately does NOT merge the identity backends. Staff live in the `Users` table (username + BCrypt hash, JWT bearer + localStorage refresh token, `POST /api/auth/login`); customers live in the `Customers` table (email + BCrypt hash, CSRF-protected `POST /api/account/login`, HttpOnly cookie refresh family). The two token families are mutually hostile by design (`spec-customer-session-044`: each refresh endpoint rejects the other subject's tokens), and merging them would touch security-sensitive code far beyond this UX requirement.

Options evaluated:

1. **Single page that sequentially authenticates against the staff backend and then the customer backend (CHOSEN).** One identifier + password pair for any role; the page tries the most likely backend first and falls back to the other on a credentials rejection.
   - *Identity collision analysis:* there is no uniqueness constraint across the two stores — a staff username may be email-shaped and a customer email may equal a staff username string. Because each backend validates only its own store, a given (identifier, password) pair is normally valid in at most one of them. The pathological case (the same identifier AND password deliberately provisioned in both stores) resolves deterministically to the backend tried first; the documented order is: identifier containing `@` → customer first, otherwise → staff first. Correctness never depends on this heuristic — it only minimizes wasted attempts, which matters because both login endpoints share the per-IP `Login` rate-limit partition (5 requests / 15 minutes): a blind fixed order would double-spend the budget for half of the users on every failed first guess.
   - *Rate limiting:* on a `429` from the first attempt the page stops immediately and surfaces the rate-limit message instead of spending the (already exhausted) budget on the second backend.
2. **Unified page with a staff/customer tab or selector.** Rejected: it forces users to classify themselves (shoppers do not know or care what "staff" means), and it leaves two visible credential paths, which is precisely the confusion R4 removes.
3. **Alias/redirect between the two existing pages with a return query parameter.** Rejected: it relocates the problem without delivering a single sign-in experience.

Old URLs: `/account/login` SHALL redirect to `/login`. The redirect is implemented twice, on purpose: a permanent (301) edge rule in `staticwebapp.config.json` for deployed deep links and crawlers, and an in-app client redirect for SPA navigation and local development where the edge rule does not exist. Existing links (the register page's "Inicia sesión") point to `/login` directly.

## Synopsis

The application SHALL expose a single sign-in page at `/login` that authenticates any role — administrator, manager, cashier or customer — with one identifier + password pair. The page SHALL establish the matching session through the role's own backend (staff: `POST /api/auth/login` + `AuthState`; customer: `POST /api/account/login` + `CustomerSessionState`) without merging the backends, SHALL try the backend selected by the input-shape order first and fall back to the other on invalid credentials, and SHALL stop on rate limiting. After a customer sign-in the page SHALL honor a local `returnUrl` (falling back to `/marketplace`); after a staff sign-in it SHALL navigate to the POS home. `/account/login` SHALL redirect to `/login` (301 at the edge, client redirect in-app). The public layout header and footer SHALL be contextual: an active staff session shows "Entrar al POS", else an active customer session shows the customer's account menu, else the anonymous "Iniciar Sesión" link. The staff and customer session containers SHALL remain isolated — the header reads each container's own state and the two never exchange tokens.

## Acceptance criteria

### Requirement: Single unified sign-in page
The system SHALL provide one sign-in page at `/login` that signs in staff and customers alike, without asking the user to pick an account type.

#### Scenario: Staff signs in through the unified page
- **GIVEN** a visitor on `/login` with active staff credentials (e.g. `admin`)
- **WHEN** they submit the unified form
- **THEN** the staff backend authenticates them, the staff session (`AuthState`) is established, and the browser lands on the POS home (`/`)

#### Scenario: Customer signs in through the unified page
- **GIVEN** a visitor on `/login` with an email-shaped identifier
- **WHEN** they submit their customer credentials
- **THEN** the customer backend authenticates them, the customer session (`CustomerSessionState`) adopts the sign-in, and the browser lands on `/marketplace` (or the `returnUrl`)

#### Scenario: Unknown credentials report one error after both backends reject
- **GIVEN** a visitor submits an identifier + password valid in neither store
- **WHEN** both backends reject the credentials
- **THEN** the page shows a single generic invalid-credentials error and stays on the form

#### Scenario: Rate limiting stops the fallback attempt
- **GIVEN** the per-IP login budget is exhausted
- **WHEN** the first backend attempt answers `429`
- **THEN** the page shows the rate-limit message and SHALL NOT send a request to the second backend

#### Scenario: Signed-in customer revisits the sign-in page
- **GIVEN** a customer session is already established in the browser
- **WHEN** the visitor opens `/login`
- **THEN** the page shows a signed-in panel with links to the profile and orders instead of the credential form

### Requirement: Return URL safety
The unified page SHALL honor a `returnUrl` query parameter for post-sign-in navigation only when it is a local relative path.

#### Scenario: Local return URL is honored after customer sign-in
- **GIVEN** a visitor opens `/login?returnUrl=%2Fmarketplace%2Fstores`
- **WHEN** they sign in as a customer
- **THEN** the browser navigates to `/marketplace/stores`

#### Scenario: Absolute return URL is ignored
- **GIVEN** a visitor opens `/login?returnUrl=https%3A%2F%2Fevil.example%2F`
- **WHEN** they sign in as a customer
- **THEN** the browser navigates to `/marketplace`, never to the external origin

### Requirement: Legacy customer sign-in URL redirects
The system SHALL redirect the retired `/account/login` URL to `/login`, preserving any query string, so existing links and bookmarks keep working.

#### Scenario: In-app navigation to the legacy URL
- **WHEN** the SPA routes to `/account/login`
- **THEN** the client navigates to `/login` with the original query string preserved

#### Scenario: Deployed deep link to the legacy URL
- **WHEN** the deployed Static Web App receives a request for `/account/login`
- **THEN** the edge answers with a permanent (301) redirect to `/login`

### Requirement: Contextual public header
The public layout header (desktop, mobile drawer and footer) SHALL reflect the active session with exactly one primary identity affordance: a staff session wins over a customer session, which wins over the anonymous state.

#### Scenario: Active POS session on the marketplace
- **GIVEN** a staff member with an active POS session in the current browser session
- **WHEN** they navigate to `/marketplace`
- **THEN** the header shows an "Entrar al POS" action pointing to the POS home (`/`) instead of "Iniciar Sesión"

#### Scenario: Active customer session on the marketplace
- **GIVEN** a customer with an active session
- **WHEN** they navigate to `/marketplace`
- **THEN** the header shows the customer's display name, "Mi perfil" and "Cerrar sesión", and no "Iniciar Sesión" link

#### Scenario: Anonymous visitor on the marketplace
- **GIVEN** neither session is established
- **WHEN** a visitor navigates to `/marketplace`
- **THEN** the header shows the "Iniciar Sesión" link pointing to `/login`

#### Scenario: Staff session takes precedence in the header
- **GIVEN** a browser holds both an active staff session and an active customer session
- **WHEN** the visitor is on a public page
- **THEN** the header shows "Entrar al POS" (the customer account menu remains reachable at its own routes); exactly one identity affordance is shown

#### Scenario: Hard reload on a public page with a valid customer session
- **GIVEN** a browser holds a valid customer refresh cookie but the page being opened (e.g. `/marketplace`) renders no account gate or storefront catalog
- **WHEN** the visitor hard-reloads the page
- **THEN** the public layout bootstraps the customer session container from the cookie and the header renders the customer's account menu, never a stale "Iniciar Sesión"

#### Scenario: Late session restoration flips the header without reload
- **GIVEN** a public page rendered while either session container was still restoring
- **WHEN** the restoration completes and the container raises its change notification
- **THEN** the header re-renders into the matching contextual state without a manual reload

### Requirement: Session isolation on public pages
The public header SHALL read the staff and customer state from their own containers only, and bootstrapping either session from a public page SHALL be side-effect free for guests. Public pages that render no session-bootstrapping component (no account gate, no storefront catalog) SHALL have their public layout bootstrap both containers once per boot; the containers' one-shot guards keep this free where a page bootstraps them itself.

#### Scenario: Guest bootstrap on a public page never redirects
- **GIVEN** a visitor without a staff refresh token browses `/marketplace`
- **WHEN** the public layout bootstraps the staff session container
- **THEN** no navigation happens and the header stays in the anonymous state

#### Scenario: Staff session containers do not leak into customer state
- **GIVEN** a staff member is signed in and a customer is not
- **WHEN** the public header renders
- **THEN** the customer menu is not shown and the customer session container still reports an anonymous session (the containers never exchange tokens or subjects)

_Rate-limit note (verified, existing API policy — not changed here): `POST /api/account/refresh` (customer, like the staff refresh) is tagged with the shared per-IP `Login` partition (5/15 min), so every page boot that runs a restore exchange spends one permit — guests included (a guest's bootstrap also reaches the refresh endpoint and is rejected). This is the pre-existing per-boot behavior of the storefront catalog bootstrapper (`StorefrontCatalog`); extending the bootstrap to the public layout makes the cost uniform across public pages instead of adding a new one. If per-IP budgets prove tight for browsing, retagging the refresh endpoints out of the `Login` partition is an API-side follow-up._

### Requirement: State containers do not navigate
Session containers SHALL NOT perform navigation as a side effect of initialization; navigation belongs to the components that guard routes.

#### Scenario: Failed staff refresh during bootstrap
- **GIVEN** a stale staff refresh token in localStorage
- **WHEN** any page bootstraps the staff session container and the refresh exchange fails
- **THEN** the container clears the stale tokens without navigating; the POS layouts' own guards still route unauthenticated users to `/login`

### Requirement: Verification checklist

- [ ] bUnit: unified page signs in staff (staff backend called, `AuthState` adopted, navigates to POS home)
- [ ] bUnit: unified page signs in a customer with an email identifier (customer backend called first, `CustomerSessionState.ApplySignIn` called, navigates to `/marketplace`)
- [ ] bUnit: both backends rejecting shows one generic error
- [ ] bUnit: `429` on the first backend does not call the second backend
- [ ] bUnit: `returnUrl` honored for local paths, ignored for absolute URLs
- [ ] bUnit: `/account/login` renders a redirect to `/login` preserving the query string
- [ ] bUnit: public header shows "Entrar al POS" (staff), the customer menu (customer), "Iniciar Sesión" (anonymous), staff precedence, late restoration
- [ ] Configuration test: `staticwebapp.config.json` contains the 301 `/account/login` → `/login` rule
- [ ] `dotnet build` and the full `tests/ArggonStores.Web.Tests` suite pass
- [ ] Playwright smoke: admin signs in via `/login` and lands on the POS; `/marketplace` header shows "Entrar al POS"; signed out it shows "Iniciar Sesión"
