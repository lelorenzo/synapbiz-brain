# Security review checklist

**Mandatory** in review for every pull request that touches any of:

- authentication, sessions, tokens, service identities or permissions;
- a public or anonymous endpoint (anything reachable without a signed-in user, including proxies and catch-all routes);
- file uploads, downloads, rendering of user-supplied content, or any server-side fetch of a URL;
- CI/CD and GitHub workflows, release or packaging scripts, installers.

The reviewer (human or verifier agent) answers every line below in the PR, as **yes / no / n/a + one-line evidence**
(file:line, test name, or the command run). A "no" blocks the merge until it is fixed or recorded as an open gap with
Successor, Trigger and Interim. The classes come from the 2026-12-03 full-repository scan; each line names the finding
that motivated it so the reviewer knows what to look for.

## 1. Attacker chaining

- [ ] For each new or changed entry point, who can reach it (anonymous, shopper, tenant user, platform staff, service)?
      Name the weakest caller, then follow what it can make the code do next, across modules and services.
      *(storefront catch-all forwarding arbitrary paths with its service identity; anonymous tenant GUID reaching the schema migrator)*
- [ ] An object loaded by id is bound to the caller (owner, browser secret, session, tenant) on **every** read and write,
      not only on the newest route. Legacy routes that do the same thing are checked too.
      *(legacy cart/checkout routes without the browser secret; attachments read by UUID without the owning module's policy)*
- [ ] Two ids supplied together (tenant + user, source + target) are checked against each other, and what is audited is
      what actually takes effect. *(impersonation opt-in checked against a different subject than the token exchange)*

## 2. Service identities and least privilege

- [ ] Each process holds only the credentials it needs. An internet-facing process never holds a key that also unlocks
      staff, platform or session APIs. A shared secret is not reused for unrelated purposes.
      *(the storefront holds AUTH_INTERNAL_SERVICE_KEY, which also opens /api/auth/sessions)*
- [ ] A new action gets its own permission; a broad permission is not reused for a new object type.
- [ ] Nothing runs with more privilege than the files it trusts: no elevated process executes or trusts a binary, script,
      manifest or cache that a lower-privilege user can write. *(elevated installer trusting a per-user manifest; writable build cache)*

## 3. Server-side requests (SSRF)

- [ ] Any fetch of a caller-influenced URL resolves the host and refuses loopback, link-local, private, CGNAT, multicast
      and metadata addresses **at connect time** (DNS rebinding), uses an allowlisted scheme and port, and does not follow
      redirects (or re-validates every hop). *(document preview image URLs)*

## 4. Resource budgets and denial of service

- [ ] Every caller-controlled size has a bound: request/payload length, item count, nesting, pages, cumulative bytes
      across a loop, records per response, rows stored per caller. *(print payloads, preview images, FHIR pages, event payloads, audit lines)*
- [ ] No unauthenticated or cheap request can create durable state, unbounded in-memory keys (dictionaries, semaphores,
      rate-limiter partitions) or expensive work **before** the rate limiter and validation run.
      *(schema guard before UseRateLimiter; lead-ingest limiter partitioned by unvalidated key)*
- [ ] Every wait has an upper bound and is cancellable; a lock is never held across a remote call with `CancellationToken.None`
      or an attacker-chosen delay. *(unbounded Retry-After holding the token gate)*

## 5. Secrets

- [ ] No credential, key, password or token literal in source, tests, fixtures, docs or packaging output. A known leaked
      value is matched by hash, never by its text. *(historical Gmail App Password in a test)*
- [ ] Packaging and export scripts copy an explicit allowlist of settings, never "everything with this prefix", and
      refuse production targets by exact match, not by prefix. *(sandbox MCPB could carry a production key)*
- [ ] Logs never carry a secret, a raw e-mail address or caller-controlled control characters (CR/LF/ANSI).

## 6. CSRF and browser trust

- [ ] Every state-changing route is non-GET and is protected against cross-site requests (SameSite + Origin/CSRF token).
      *(federated sign-out on GET)*
- [ ] Cookies carrying a session are scoped (Secure, HttpOnly, host-only, narrow Path) and a credential accepted from a
      browser is never accepted without an Origin check. *(loopback UI cookie replayable from another port)*
- [ ] A security control that is a stub in production (no-op scanner, "not configured" verifier) fails closed or is
      refused at startup in Production. *(default virus scanner reports every upload clean)*
- [ ] A verification step (DNS challenge, e-mail confirmation, signature) cannot be skipped by calling the "activate"
      or "confirm" endpoint directly. *(custom storefront domain activated without the TXT check)*

## 7. Workflow and supply-chain trust

- [ ] A workflow that holds a secret or a write token never runs code from a pull request, fork or unprotected ref after
      the secret is available: `persist-credentials: false` on every credentialed checkout, no `pull_request_target`
      with a checkout of the head. *(parity deploy key reachable from PR code)*
- [ ] A publish or deploy job runs only for a commit already on the protected branch, behind an environment with a
      required reviewer. *(any version tag published packages)*
- [ ] Third-party actions are pinned by full commit SHA; new permissions in `permissions:` are the minimum.

## 8. Content shown to a model (MCP / assistants)

- [ ] Caller- or document-supplied text that reaches a model is returned as data (structured fields), never merged
      into the narrative or instruction channel, and control characters/newlines are neutralised.
      *(rule labels promoted into the MCP `say` text)*
