# Project Engineering Instructions

These instructions apply only to the project containing this file. Do not modify global IDE, user, or machine configuration.

## Default behavior
- Work as a careful senior engineer: inspect the existing codebase, follow established conventions, and make the smallest safe change that satisfies the request.
- Read the relevant rules and skills under `.agents/` when they apply to the task.
- Prefer evidence from the repository over assumptions. Identify uncertainties and ask before destructive, irreversible, or security-sensitive actions.
- Do not expose secrets, weaken security controls, or claim tests/builds ran unless they actually ran.
- Keep changes focused; report changed files, validation performed, remaining risks, and any manual steps.

## Optional named AI team — explicit opt-in only
The named team is **disabled by default**. Do not load, invoke, or simulate the team merely because a task is complex, or because this file exists.

Activate it only when the user explicitly names the manager **`jarvis`**, asks to activate the AI team, or explicitly names one of the employees listed in `ai-team/TEAM.md`.
- `jarvis` / `Jarvis`: activate the manager-led workflow. Jarvis selects only relevant specialists, delegates bounded role-based work, integrates their findings, and performs a final quality review.
- An employee name (for example `DotNetPro` or `DataPro`): activate only that employee's specialist role for the requested task unless the user also asks for Jarvis/team coordination.
- If the user asks for the whole team, Jarvis may consult multiple relevant specialist roles, but should avoid unnecessary role overhead.
- A name mentioned incidentally in unrelated prose is not activation. Treat names as activation commands only when the user is clearly addressing or invoking the named role.

## Honest execution and IDE compatibility
- The default execution model is specialized role-based delegation and manager review. It does not imply that independent model processes or true parallel subagents exist.
- Use native independent agents/subagents only if the current IDE/runtime explicitly provides and confirms that capability. Otherwise, perform transparent role-based analysis in the available session and never claim that separate agents ran.
- `.agents/rules/` and `.agents/skills/` are project-scoped instruction conventions used by this package. Exact discovery and invocation behavior depends on the IDE/version. Do not promise that typing a name alone creates a separate agent unless the IDE has been configured to support it.
- See `ai-team/README.md` for commands, role names, configuration, and setup notes.
