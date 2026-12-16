---
name: react-feature
description: Implements and reviews React/TypeScript pages, components, forms and interactions using existing UI, routing, state, API and accessibility patterns.
---

# React Feature

Inspect package scripts, versions, tsconfig, routing, state, API services, UI library, tokens, breakpoints and tests. Define the user goal and behavior, including loading, empty, error, success and disabled states. Reuse components, tokens and the existing design system.

## Code and types
- Keep components focused and API calls in the service layer. Avoid duplicate requests and unnecessary effects.
- Define public boundary types. Prefer inference when clear; use explicit types at public interfaces.
- Avoid `any`, unsafe casts and non-null assertions without a narrow reason.
- Narrow `unknown` and validate untrusted runtime data. Preserve serialized contracts and compiler settings.

## Accessibility and UX
- Use semantic HTML, associated labels, descriptions and validation messages. Prefer native semantics over unnecessary ARIA.
- Ensure keyboard operation, visible focus, logical focus order and accessible names. Do not rely on color alone.
- Manage focus and announcements for dialogs and dynamic errors.
- Preserve responsive behavior. Review hierarchy, spacing, labels, contrast, focus, validation and all states.
- Rank review findings by impact. Never claim full accessibility compliance from lint or automated checks alone.

## Checks
Run actual type-check, lint, tests and build available. Add edge-case tests and report results.
