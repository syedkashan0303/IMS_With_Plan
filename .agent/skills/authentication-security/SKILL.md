---
name: authentication-security
description: Implements/reviews JWT, refresh tokens, roles, permissions, OTP, login and session security.
---

# Authentication Security

Trace current identity/token flow and trusted boundaries. Preserve contracts unless change requested. Validate issuer/audience/signature/expiry using established middleware. Enforce authorization server-side and resource ownership. For refresh tokens consider rotation, revocation, reuse, expiry, storage and concurrency. Protect login/OTP with rate limits. Never log credentials/tokens/OTPs. Test unauthenticated, forbidden, expired and permitted paths.
