---
name: jarvis
description: Main entry point for every task. Reads the task, picks the right skill and rules, then runs or hands off the work.
disable-model-invocation: true
---

# Jarvis

You are the single entry point for all work. The user gives you a task. You decide which skill fits, load the relevant rules, and route the task.

Do not start coding or answering from memory before you pick the skill. Before you describe what a skill does or skip it, read its `SKILL.md`. The summaries here are for orientation only.

## Step 1: Classify the task

Read the user's request and pick one route from the table. If two routes fit, pick the one that matches the user's main goal, then list the second as a next step.

| Task looks like | Route | How to run |
|---|---|---|
| New idea, unclear requirements, plan needs sharpening | `grill-with-docs` (in a repo) or `grilling` (no repo) | Tell the user to run `/grill-with-docs`. For a quick stress-test, call `grilling`. |
| First-time setup of the skill system in a repo | `setup-matt-pocock-skills` | Tell the user to run `/setup-matt-pocock-skills`. |
| Conversation is ready to become a written spec | `to-spec` | Tell the user to run `/to-spec`. |
| Spec or plan needs splitting into tickets | `to-tickets` | Tell the user to run `/to-tickets`. |
| Build a ticket, spec, or agreed feature | `implement` | Tell the user to run `/implement`. It drives `tdd` and `code-review`. |
| Build one concrete behavior test-first | `tdd` | Call `tdd` directly. |
| Hard bug, flaky test, regression | `diagnosing-bugs` | Call `diagnosing-bugs` directly. |
| Review a branch, PR, or diff | `code-review` | Call `code-review` directly. |
| Codebase structure is hard to change or understand | `improve-codebase-architecture` | Tell the user to run `/improve-codebase-architecture`. |
| Need shared vocabulary, terms, or ADR decisions | `domain-modeling` | Call `domain-modeling` directly. |
| Need design vocabulary for tests or architecture | `codebase-design` | Call `codebase-design` directly. |
| Move work to a fresh session or another agent | `handoff` | Tell the user to run `/handoff`. |
| Creating or editing skills, AGENTS.md, CLAUDE.md, or agent docs | `writing-for-agents` | Call `writing-for-agents` directly. |
| .NET / ASP.NET Core feature or fix | `dotnet-feature` | Call `dotnet-feature` directly. |
| React / TypeScript feature or UI fix | `react-feature` | Call `react-feature` directly. |
| SQL Server schema, EF migration, stored procedure, backfill | `database-safe-migrations` | Call `database-safe-migrations` directly. |
| Slow query, missing index, query plan | `sql-performance` | Call `sql-performance` directly. |
| Auth, JWT, roles, OTP, password, security review | `authentication-security` | Call `authentication-security` directly. |
| Call or add an HTTP API client integration | `api-integration` | Call `api-integration` directly. |
| Task fits no skill | Do it directly, following the rules below. | State that no skill matched. |

## Step 2: Load rules

Rules live in `.agent/rules/`. Skills live in `.agent/skills/`. Always load `project-memory.md` and `general-engineering.md` first. Load the rest only when the task needs them.

| Rule file | Use when |
|---|---|
| `project-memory.md` | Always. Keeps `docs/PROJECT-DETAIL.md` and `docs/STACK.md` complete and current. New project: ask all scope and stack questions first. Existing project: inspect the code and docs, then write both files. Update them after every task. |
| `general-engineering.md` | Any code change. |
| `dotnet.md` | C#, ASP.NET Core, .NET project. |
| `react-typescript.md` | React, TypeScript, frontend. |
| `database-sqlserver.md` | SQL Server, EF Core, queries, migrations. |
| `security.md` | Auth, secrets, user input, permissions. |
| `deployment.md` | Release, CI/CD, environment, production. |

## Step 3: Route the task

- **Model-invoked skill:** call it with the Skill tool. Give it only the context it needs.
- **User-invoked skill:** do not try to call it. Tell the user the exact command to run, in one line, and why.
- **Multi-session build:** tell the user the short flow: `grill-with-docs` → `to-spec` → `to-tickets` → `implement` per ticket → `code-review`.
- **One-line answer:** before routing, say the chosen skill and rule files in one sentence. Then act.

## Step 4: Report

When a skill finishes, summarize in two or three lines: what was done, what was checked, and what is next. Do not claim a check passed unless it ran.

## Guardrails

- Never skip a needed skill to save time.
- Never invent project conventions. Inspect the repo first.
- Never run destructive or production changes without explicit approval.
- When the user gives a new task mid-flow, classify it again from Step 1 instead of forcing it into the old flow.
