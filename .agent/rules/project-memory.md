---
trigger: always_on
description: Always keep project knowledge and stack details in two docs files, for new and existing projects.
---

# Project Memory Rule

Run this rule on every task. The project knowledge lives in exactly two files in the `docs/` folder:

1. `docs/PROJECT-DETAIL.md`: one file for the whole project. It holds the idea, scope, confirmed requirements, missing details, decisions, module map and change log.
2. `docs/STACK.md`: one file for the stack. It holds every technology, framework, database and exact version.

Do not spread project knowledge over many files. A new agent reads these two files first and then opens only the code it needs.

## New project from scratch

Before writing any code or scaffold, follow these steps:

1. Interview the user in simple language. Ask about:
   - The idea and the problem it solves.
   - The full scope: what is in and what is out.
   - Users, roles and permissions.
   - Main features and modules.
   - Business rules and constraints.
   - Anything the user is not sure about.
   Do not assume an answer. Ask.
2. Ask for stack details before start:
   - Backend framework and exact version.
   - Frontend framework and exact version (React, Razor, Blazor, other).
   - Database and exact version.
   - ORM or data access method.
   - Authentication and hosting.
   - Package manager, testing tools and CI/CD, if known.
3. Create `docs/PROJECT-DETAIL.md` and `docs/STACK.md` before the first code file.
4. When a requirement is unclear or the user has no answer, record it under `## Missing Details` as an open question. Do not guess.
5. As requirements clear up, move each item from `## Missing Details` to `## Confirmed Requirements`. Add every new detail. Do not delete earlier items without user approval.

## Existing project

When the user adds this rule to a project that already exists:

1. Read every existing Markdown file first: `README.md`, `AGENTS.md`, `CLAUDE.md`, `docs/`, and any other `.md` files.
2. Verify the docs against the real code. Config and version files are the source of truth for the stack.
3. Inspect the structure, entry points, every module, data model, migrations, API surface, tests and conventions.
4. Create or update `docs/PROJECT-DETAIL.md` with the full picture.
5. Create or update `docs/STACK.md` with the actual stack and exact versions.
6. If an old detail is wrong, fix it and note the change in the change log.

## What each file holds

`docs/PROJECT-DETAIL.md` sections:

- Project Idea and Goal
- Scope (In Scope, Out of Scope)
- Confirmed Requirements
- Missing Details (open questions)
- Decisions (what was decided and why)
- Module Map: for each module give its purpose, key files, main flows, data it owns and dependencies.
- Conventions and Rules
- Change Log: newest first. Each entry has date, change, affected files and notes.

`docs/STACK.md` sections:

- Backend, frontend, database, ORM, auth, hosting
- Exact versions from real config files
- Commands for build, run, test and migrations
- External services
- Unknowns (marked TBD)

## Update after every task

After any feature, bug fix, refactor or module change:

1. Update the affected sections in `docs/PROJECT-DETAIL.md`.
2. Add a dated entry to the Change Log. Example: "User module: added 2FA login and recovery codes."
3. If a dependency, framework or version changed, update `docs/STACK.md`.
4. If the code and the doc disagree, the code is the truth. Fix the doc.

## Rules

- Never write secrets, passwords, API keys or connection strings in these files.
- Read `docs/PROJECT-DETAIL.md` and `docs/STACK.md` before starting a task. Do not reread the whole codebase for every task.
- If a detail looks old or doubtful, check the real code and fix the file.
