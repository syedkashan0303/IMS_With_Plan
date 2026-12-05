---
name: database-safe-migrations
description: Plans database migrations/backfills with backward compatibility, preflight checks, rollout and recovery.
---

# Database Safe Migrations

Classify change and inspect all consumers. Prefer expand-and-contract for breaking changes: add compatible schema, deploy compatible code, backfill/verify, switch consumers, remove old schema only in separately approved phase. Estimate locks, downtime, data volume and resumability. Include preflight/validation/recovery guidance. Never assume destructive changes can be rolled back. No production migration without approval.
