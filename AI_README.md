# Antigravity Project-Only Engineering System

A repository-scoped engineering instruction pack for .NET, SQL Server, React/TypeScript, security, testing, deployment, and project workflows.

## Named AI team (optional)
This package includes **Jarvis**, a configurable engineering manager, and named specialist roles. The team is **disabled by default** and only activates when explicitly invoked by name or when the user explicitly asks to activate the team. See `ai-team/README.md`, `ai-team/TEAM.md`, and `ai-team/team.json`.

The default team mode is specialized role-based delegation with Jarvis review. This does not guarantee separate agent processes: actual independent-agent support and automatic name routing depend on the installed IDE/runtime. Do not claim that separate agents ran unless the runtime confirms it.

## Install in one project only
1. Extract the ZIP.
2. Copy the contents of the `antigravity-project-only-engineering-system` folder into the root of the target repository.
3. Open the repository as a project/workspace in Antigravity.
4. Review `AGENTS.md`, `.agents/rules/`, `.agents/skills/`, and the version-specific project instruction settings available in your IDE.
5. Keep the files inside the repository to preserve project-only scope. Do not install them into global/user configuration locations.


## Install

1. Extract this ZIP.
2. Copy the contents of the extracted folder directly into the ROOT of the project you want Antigravity to use them in.
3. If prompted about existing files, do not blindly overwrite them. Compare/merge the existing `AGENTS.md` and `.agents` files first.
4. Open that project as the workspace in Antigravity, then start a new conversation/session.
5. Verify that project instructions, rules, and skills are discovered.

Expected project structure:

```text
your-project/
├── AGENTS.md
└── .agents/
    ├── rules/
    └── skills/
```

## Scope and token use

- These instructions are intended for this project only.
- Rules and skills are organized so the agent can use relevant guidance for the current task rather than loading every skill at once.
- Skills are available for discovery; this does not guarantee every skill runs automatically on every request.
- Keep the configuration in the project root. Do not copy it into every subfolder.

## Notes

- This package does not run scripts, install software, or change global Antigravity settings.
- The optional `ai-team-operating-system` skill is opt-in only; use it only when explicitly requested.

## Project scope and safety
- No global IDE or machine settings are changed by this package.
- Existing rules and skills remain available; load only those relevant to the task.
- Ask before destructive/irreversible operations and report validation honestly.

## Contents
- `AGENTS.md`: project-level instructions and explicit team opt-in boundary.
- `.agents/rules/`: language, database, deployment, and security guidance.
- `.agents/skills/`: task-specific workflows.
- `ai-team/`: named team roster, configuration, prompts, and operating guide.
- `VERIFY-IN-ANTIGRAVITY.md`: read-only verification checklist.
