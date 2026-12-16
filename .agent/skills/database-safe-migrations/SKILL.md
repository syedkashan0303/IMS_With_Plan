---
name: database-safe-migrations
description: Plans and reviews SQL Server schema, query, stored procedure, EF mapping and migration changes with backward compatibility, preflight checks, rollout and recovery.
---

# Database Safe Migrations

Inspect schema, constraints, indexes, mappings, migrations, procedures, callers and data volume. Confirm the desired behavior. Check types, precision/scale, nullability, lengths, defaults and result shape.

## Safety
- Classify the change. Prefer backward-compatible additive changes.
- For breaking changes, use expand-and-contract: add compatible schema, deploy compatible code, backfill/verify, switch consumers, then remove old schema only in a separately approved phase.
- Parameterize values. Consider transactions, locks, downtime, concurrency and resumability.
- Review generated EF migrations before use.

## Rollout and recovery
Include preflight, validation and recovery guidance. Never assume destructive changes can be rolled back. Never run destructive or production changes without explicit approval. Validate safely and report results.
