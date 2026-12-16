---
name: dotnet-feature
description: Implements ASP.NET Core/.NET features using existing architecture, DI, DTO validation, API conventions, EF Core data access and tests.
---

# Dotnet Feature

Inspect target framework, nearby endpoints/controllers, services, DTOs, mappings, EF Core DbContext, migrations, DI lifetimes, authorization and tests. Trace request-to-data flow. Make the smallest complete change in established layers.

## Application and data access
- Follow existing entity, relationship, delete behavior, nullability, precision, index and concurrency patterns.
- Project read-only results, avoid N+1 and unbounded materialization, and do not use tracking when it is not needed.
- Respect the scoped DbContext lifetime.
- Review generated migrations; never apply to production without approval.

## API contract and errors
- Keep DTOs and contracts explicit; check OpenAPI and callers.
- Use correct status codes and safe error envelopes. Separate validation errors from unexpected failures.
- Never leak stack traces or secrets. Keep correlation IDs and structured diagnostics without sensitive payloads.
- Check nullability, dates, decimals, enums and pagination. Review callers before breaking changes.

## Checks
Check validation, nulls, cancellation, transactions, concurrency, compatibility and authorization. Add focused tests and contract tests/docs where useful. Run actual build/tests and report files and results. Never invent conventions or refactor unrelated modules.
