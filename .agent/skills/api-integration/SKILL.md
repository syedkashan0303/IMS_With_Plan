---
name: api-integration
description: Integrate and debug third-party HTTP APIs (REST, GraphQL, webhooks) with a client wrapper, auth lifecycle, timeouts, retries with jitter, rate limits, pagination, error mapping, contract tests and outage handling. Use when connecting to an external API, building an API client, receiving webhooks, or fixing 401, 403, 429, timeout and sync problems.
---

# API Integration

External APIs are hostile dependencies. Their uptime is not your uptime. Design for their failure. This skill covers consuming external APIs. It does not cover designing your own endpoints.

## When to use

- Connecting to a new third-party REST or GraphQL API (payments, email, SMS, maps, AI, CRM).
- Building or reviewing a resilient API client.
- Receiving webhooks (signature check, duplicates, ordering).
- Debugging 401, 403, 429, timeouts, CORS, flaky calls or wrong data.
- Syncing data from a provider into a local database.

## Workflow

### 1. Discovery first

Read the API docs or OpenAPI spec and record:

- Auth method: API key, OAuth2, JWT, HMAC signing. Which headers, token lifetime, refresh flow.
- Base URLs for sandbox and production. Version pinning (path, header or query).
- Rate limits: per key, per endpoint, headers that report quota and reset.
- Pagination style: cursor, page number or link header.
- Error body format and error code catalog.
- Webhook guarantees: signing secret, retries, ordering, event IDs.
- Data formats: IDs, dates, decimals, money, enums.

If the docs are missing or unclear, ask the user or inspect the spec. Never guess an endpoint or field name. Prefer a raw `curl` check before writing client code.

### 2. Client layer

All calls to one provider live in one client module. Auth, base URL, headers, serialization and error mapping stay inside it.

- The app calls a domain interface. Provider field names and error codes never leak into business logic.
- Credentials go in headers, never in URLs. Keep secrets in config or a secret store. Never hardcode, print or log them.
- Use explicit connect and read timeouts. Set them per attempt and set a total deadline.
- Treat external IDs as strings. Treat money as minor units or decimal, never float.
- Validate response shapes. Fail loudly on malformed or unexpected bodies.
- Log request ID, status and latency. Redact auth headers and sensitive payloads. Never log tokens.
- Emit metrics for latency and error rate per endpoint.

### 3. Auth lifecycle

- Refresh tokens before expiry, not after a 401 storm.
- Use a single refresh under concurrency (lock or single-flight). Waiting callers reuse the new token.
- On 401, refresh once and retry once. Never loop.
- Prefer short-lived tokens or rotatable keys over long-lived static secrets.
- Use the narrowest scope the integration needs.

### 4. Resilience: timeouts, retries, circuit breaker

| Status or failure | Retry? | Action |
|---|---|---|
| 429 Too Many Requests | Yes | Honor `Retry-After`; otherwise backoff with jitter |
| 500, 502, 503, 504 | Yes, safe calls only | Backoff with jitter |
| Timeout, connection reset, DNS | Yes, safe calls only | Backoff with jitter |
| 400, 405, 409, 410, 412, 415, 422 | No | Fix the request or state |
| 401 | Once | Refresh token, retry once |
| 403 | No | Check scope, permissions or plan |
| 404 | No | Check ID, URL or missing permission |

Retry rules:

- Retry only idempotent calls: GET, PUT, DELETE, HEAD.
- POST and PATCH are not safe. Retry only when you send a stable `Idempotency-Key` for the same business operation.
- Backoff with full jitter: `sleep = random(0, min(cap, base * 2^attempt))`. Base 1s, cap 30 to 60s, max 3 to 5 attempts.
- If a 429 or 503 response has `Retry-After`, obey it.
- Bound retries with a total deadline. Do not let a hung provider hold your request thread.
- Add a circuit breaker for sustained failure. After N failures in a window, stop calling and probe with one request.
- If a call is slow and the user does not need the result now, queue it.

### 5. Pagination and sync

- Prefer cursors over page numbers.
- Stop on the API's own signal (`has_more`, missing next cursor, empty page), never on item count alone.
- Dedupe by item ID. Concurrent writes can move items between pages.
- Make long syncs resumable. Save the cursor or sync token.
- If you stop early, state that results are partial.
- Follow rate-limit headers and pace bulk jobs behind user-facing calls.

### 6. Webhooks (inbound)

1. Read the raw body before parsing.
2. Verify the signature with the provider secret. Use constant-time compare.
3. Check idempotency using the event ID. Providers retry and can deliver duplicates.
4. Return 2xx fast. Enqueue the slow work.
5. Tolerate out-of-order and duplicate events. Treat the payload as untrusted input.

### 7. Error mapping

Map provider errors to your own error types, for example:

- `AuthFailed` (401, 403)
- `RateLimited(retryAfter)` (429)
- `NotFound` (404)
- `ValidationFailed` (400, 422)
- `Conflict` (409)
- `ProviderUnavailable` (5xx, timeout)

Never show provider stack traces or raw bodies to end users.

### 8. Testing

- Mock the HTTP handler in unit tests. Tests never call live APIs.
- Save sanitized real responses as fixtures. Run contract tests in CI to catch schema drift.
- Test these cases: timeout, 429, 5xx, 401 with refresh, malformed JSON, empty page, duplicate webhook, signature mismatch.
- Use sandbox keys in dev and test. Live keys only on explicit request.

### 9. Outage plan

- Feature-flag the integration.
- Define degraded behavior: queue the work, show cached data, or disable the feature cleanly.
- Write a short runbook: how to detect provider issues, who to contact, how to fail over.
- Pin the API version. Notice deprecated fields and new error codes in logs.

## .NET specifics

- Use `IHttpClientFactory` with a typed or named client. Configure `BaseAddress`, timeout and default headers once.
- Pass `CancellationToken` on every call.
- Use a standard resilience handler or Polly for retries, timeout and circuit breaker. Do not write retry loops in each service.
- Load base URL, keys and options from `IOptions` plus environment config or user secrets.
- Check `IsSuccessStatusCode`. Read the provider error envelope for details.
- Match `System.Text.Json` naming and case settings to the API. Keep DTOs explicit.
- Do not create a new `HttpClient` per call. Respect handler lifetime.
- Do not log request bodies by default.

## React and TypeScript specifics

- Never ship provider secrets in browser code. Any key in the bundle is public.
- Call third-party APIs from the browser only when the provider allows CORS and has browser-safe keys. Otherwise call your backend proxy.
- Keep API calls in the existing service layer.
- Use `AbortController` for timeout and user cancellation.
- Map errors to clear UI states. Do not retry 4xx from the client. Retry only safe GET when needed.

## Output gates

Before you finish, confirm:

- No secret appears in a URL, code literal, log or error message.
- Every call has an explicit timeout and a total deadline.
- Retry logic separates 4xx (do not retry) from 429 and 5xx (backoff and retry).
- Backoff includes jitter, and `Retry-After` is honored.
- POST or PATCH retry is guarded by an idempotency key.
- Pagination ends on the API signal, and partial results are stated.
- Webhook handler verifies the signature on the raw body before parsing.
- Tests mock HTTP, and the real build and tests ran.
- Unresolved assumptions are written down.

## Common pitfalls

- No timeouts: one slow provider takes down your service.
- Retrying `POST /charges` without an idempotency key: double charges.
- Trusting webhook payloads without a signature check: anyone can forge events.
- Assuming HTTP 200 means success: check the body for `error` or partial failures.
- Assuming page numbers are stable during concurrent writes.
- Scattering provider field names through business logic: migration becomes painful.
- Testing against production keys: real charges and real emails.
- One giant `catch` around a call: 401, 429 and 500 need different responses.
- Parsing 64-bit IDs as JavaScript numbers: precision loss. Keep IDs as strings.
- No plan for provider downtime: checkout hard-fails during the outage.
