---
trigger: model_decision
description: Use for deployment, hosting, environment config, IIS/runtime, network or production troubleshooting.
---

# Deployment Rules
- Establish hosting model, environment, runtime, identity and network path from evidence.
- Compare config without exposing secrets; distinguish startup, auth, DNS/network and database errors.
- Prefer reversible changes and rollback plans.
- Never deploy or change production permissions/network/firewall without approval.
- Verify actual deployed behavior when possible and report unverified checks.
