# AGENTS.md

This folder is the project skill pack. It works with Claude Code, Gemini and Freebuff.

## Entry point: Jarvis

For any task, the user runs `/jarvis <task>`. Jarvis is the main router. It reads the task, picks the right skill and rules, then routes the work. See `.agent/skills/jarvis/SKILL.md`.

If the user gives a task without calling Jarvis, read `.agent/skills/jarvis/SKILL.md` and follow its routing steps.

## Always do first

1. Read `.agent/rules/project-memory.md` and `.agent/rules/general-engineering.md`. These two rules always apply.
2. Read `docs/PROJECT-DETAIL.md` and `docs/STACK.md` in the project if they exist. Do not reread the whole codebase when these files answer the question.
3. Pick one matching skill from the index below. Read that skill's `SKILL.md` before you act.

## Rules index

| File | Applies |
|---|---|
| `.agent/rules/project-memory.md` | Always. Keeps `docs/PROJECT-DETAIL.md` and `docs/STACK.md` complete and current. |
| `.agent/rules/general-engineering.md` | Always for code work. Small changes, real checks, no guessing. |
| `.agent/rules/dotnet.md` | C#, .NET, ASP.NET Core, EF Core. |
| `.agent/rules/react-typescript.md` | React, TypeScript, frontend. |
| `.agent/rules/database-sqlserver.md` | SQL Server, queries, indexes, migrations. |
| `.agent/rules/security.md` | Auth, secrets, user input, permissions. |
| `.agent/rules/deployment.md` | Release, CI/CD, environment, production. |

## Skills index

### Entry point

| Skill | Invoked by | What it does |
|---|---|---|
| `jarvis` | User (`/jarvis`) | Reads the task, picks the skill and rules, and routes the work. |

### Stack skills

| Skill | Invoked by | What it does |
|---|---|---|
| `dotnet-feature` | Model | ASP.NET Core/.NET features with DI, DTOs, EF Core data access and API errors. |
| `react-feature` | Model | React/TypeScript features with types, states, accessibility and UX review. |
| `database-safe-migrations` | Model | SQL Server schema, EF migrations, procedures and backfills with safe rollout. |
| `sql-performance` | Model | Finds and fixes slow queries with plans, indexes and safe measurement. |
| `authentication-security` | Model | Auth, JWT, roles, OTP, passwords and security review. |
| `api-integration` | Model | Adds or changes HTTP API client integrations safely. |

### Process skills

| Skill | Invoked by | What it does |
|---|---|---|
| `grill-with-docs` | User (`/grill-with-docs`) | Interviews you to sharpen an idea and writes ADRs and glossary terms. |
| `grilling` | Model | Stress-tests a plan or idea with hard questions. |
| `domain-modeling` | Model | Builds shared vocabulary, edge cases and ADR decisions. |
| `to-spec` | User (`/to-spec`) | Turns the conversation into a spec and publishes it to the tracker. |
| `to-tickets` | User (`/to-tickets`) | Splits a spec or plan into tracer-bullet tickets with blockers. |
| `implement` | User (`/implement`) | Builds a ticket or spec using `tdd` and `code-review`. |
| `tdd` | Model | Builds one behavior at a time, test-first (red, green, refactor). |
| `codebase-design` | Model | Design vocabulary for modules and test seams. |
| `diagnosing-bugs` | Model | Finds the cause of hard bugs with a tight feedback loop, then fixes with a test. |
| `code-review` | Model | Reviews a diff on two axes: standards and spec. |
| `improve-codebase-architecture` | User (`/improve-codebase-architecture`) | Finds deepening opportunities and reports them in an HTML report. |
| `setup-matt-pocock-skills` | User (`/setup-matt-pocock-skills`) | One-time repo setup for tracker, triage labels and domain docs. |
| `handoff` | User (`/handoff`) | Writes a handoff document so another session can continue. |
| `writing-for-agents` | Model | Guidance for writing skills, AGENTS.md and agent docs. |

## Main flow: idea to ship

`grill-with-docs` -> `to-spec` -> `to-tickets` -> `implement` per ticket -> `code-review`

## Project starter flow: new or existing project

1. `.agent/rules/project-memory.md` runs first.
2. New project: Jarvis asks about the idea, scope, missing details and full stack before any code. It creates `docs/PROJECT-DETAIL.md` and `docs/STACK.md`.
3. Existing project: Jarvis reads all Markdown files, inspects the code and modules, then creates or updates the same two files.
4. After every task, Jarvis updates the affected file and adds a dated change log entry.

## Install in a project

- Copy this pack to the project root. The pack already has `.agent/skills` and `.agent/rules`. For Claude Code, copy `.agent/skills` to `.claude/skills` and `.agent/rules` to `.claude/rules`. For other agents, copy them to `.agents/skills` and `.agents/rules`.
- Keep `AGENTS.md` at the project root. For Claude Code you can add a `CLAUDE.md` with one line: `Read AGENTS.md`.
- Always-on rules are `project-memory.md` and `general-engineering.md`. Load them in every session.
- If you copy skill folders one by one, keep `jarvis` and its routing table in sync with the installed skills.

## Guardrails

- Never expose secrets, run destructive data changes or deploy to production without explicit approval.
- Never claim a check passed unless it ran.
- Do not invent project conventions. Inspect the repo first.
