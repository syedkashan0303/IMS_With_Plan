# Jarvis Named AI Team

This folder defines an optional, project-scoped named AI team. **It is disabled by default.** It does not alter global IDE settings and it does not guarantee that an IDE will spawn separate agents.

## Activation commands

Use explicit wording in your prompt:

- **Manager-led team:** `Jarvis, activate the team and review this project for ...`
- **Manager-led task:** `Jarvis, implement ... using only the specialists you need.`
- **Single specialist:** `DotNetPro, review this API endpoint ...`
- **Single specialist:** `DataPro, inspect this SQL query for performance ...`
- **Single specialist:** `Guardian, perform a security review of ...`

The names activate roles only when the user is clearly addressing/invoking them. A casual mention of a name is not enough. If you name one employee, only that employee is active unless you explicitly request Jarvis/team coordination.

## Named roster

| Name | Role | Use for |
|---|---|---|
| `jarvis` | Engineering Manager / Team Coordinator | Scope, prioritization, delegation, synthesis, final quality review |
| `Architect` | Solution Architect | Boundaries, architecture, trade-offs, integration design |
| `DotNetPro` | Senior .NET Engineer | .NET Framework/Core, APIs, services, EF Core, DI, auth integration |
| `ReactPro` | Senior Frontend Engineer | React, TypeScript, JavaScript, jQuery, HTML/CSS, frontend integration |
| `Pixel` | UI/UX Designer | Usability, interaction design, responsive layout, accessibility guidance |
| `DataPro` | Database Engineer | SQL Server, schema, indexes, queries, stored procedures, migrations |
| `Guardian` | Security Engineer | Threat modeling, auth/authz, secrets, validation, security review |
| `QAMaster` | QA / Testing Engineer | Test strategy, edge cases, regression, acceptance criteria, release checks |

Canonical names are defined in `team.json`. You may change aliases there; update the activation examples if you change canonical names.

## How Jarvis delegates

1. Parse request, constraints, definition of done, and project scope.
2. Inspect relevant files/rules/skills before delegation.
3. Choose only relevant specialists; do not call every role for every task.
4. Give each specialist a bounded task and expected evidence.
5. Integrate the findings and resolve contradictions.
6. Run feasible validation and review changed code for correctness, security, regressions, and maintainability.
7. Report what was actually done, what was tested, and any limitations.

Default mode is **specialized role-based delegation plus manager review**. Role labels are structured instructions, not proof of separate agent processes. If the IDE/runtime supports real independent agents, they may be used only when that support is available and configured. Never claim separate agents ran when they did not.

## Project-only installation (Antigravity)

1. Extract this package.
2. Copy the contents of the `antigravity-project-only-engineering-system` folder into the root of the target repository, preserving `.agents/`, `AGENTS.md`, `ai-team/`, and the other root files.
3. Open that repository as the project/workspace in Antigravity.
4. Review `AGENTS.md` and the `.agents/rules/` and `.agents/skills/` conventions supported by your installed Antigravity version.
5. Do not copy these files into global/user configuration folders if you want project-only scope.

This package uses repository-level `AGENTS.md` plus `.agents/rules/` and `.agents/skills/` conventions. IDE behavior can vary by version; if a particular version does not automatically discover `AGENTS.md`, add the content through that version's documented project/workspace instruction mechanism. Do not invent unsupported agent configuration fields or assume an agent is registered just because a Markdown profile exists.

## Team configuration

Edit `team.json` to change the manager name, employee names/aliases, role descriptions, activation policy, and review policy. `enabledByDefault` must remain `false` unless the user intentionally chooses otherwise. Configuration describes the intended behavior; it does not override IDE/runtime capabilities.

## Safety and scope

- Project-only: no global configuration changes.
- Opt-in: no team activation by default.
- Least delegation: only relevant roles are used.
- Human control: ask before destructive or irreversible actions.
- Transparency: report evidence and tool/test limits honestly.
