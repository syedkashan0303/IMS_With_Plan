---
trigger: model_decision
description: Use for C#, .NET, ASP.NET Core, EF Core, DI, middleware and backend tests.
---

# .NET Rules
- Confirm target framework and follow existing architecture, DI lifetimes, API envelopes and naming.
- Keep business logic in established service/domain layers; use async I/O consistently.
- Validate DTOs and enforce authorization server-side; use cancellation where surrounding patterns support it.
- Respect scoped lifetimes; never resolve scoped services from root provider.
- Inspect mappings, migrations, procedure callers, transactions and nullability before data changes.
- Never leak stack traces/secrets; check callers before changing API contracts.
- Run actual build/tests and report results.
