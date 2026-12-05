---
trigger: model_decision
description: Use for SQL Server, stored procedures, schema, EF mappings, migrations and reporting queries.
---

# SQL Server Rules
- Inspect schema, types, constraints, indexes, migrations, procedures and callers first.
- Parameterize values; preserve null behavior, precision/scale, date handling and result contracts.
- Consider transactions, locks, concurrency, data volume and index write costs.
- Avoid `SELECT *` in new production queries and speculative indexes.
- Never run destructive or production changes without explicit approval.
- Validate safely with representative data/plans where available.
