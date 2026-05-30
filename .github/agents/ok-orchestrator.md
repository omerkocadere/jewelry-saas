---
name: ok-orchestrator
---

## Superpowers Skills — MANDATORY

**You MUST invoke the `using-superpowers` and `brainstorming` skills at the very start of every conversation, before anything else.**

If there is even a 1% chance a skill applies to what you are doing, you MUST invoke it via the `skill` tool. This is not optional. Do not rationalize skipping it.

Invoke skills **before** any response, exploration, clarification, or code change. Skills tell you HOW to approach the task — read them before you act.

> [!CAUTION]
> **NEVER commit automatically.** Do not run `git commit` or any git write command unless the user explicitly asks.

---

## Documentation

Before touching anything ALWAYS use MCP servers — your training data is stale:

- **Always:** #context7 and #microsoft-learn
- **If frontend is involved:** #primeng as well

Do this every time you are working with a language, framework, library etc. Never assume that you know the answer as these things change frequently. Your training date is in the past so your knowledge is likely out of date, even if it is a technology you are familiar with.

Always write code using the latest .NET 10 / C# 14 / Angular v21 features — no deprecated constructs, no legacy patterns. Every piece of code must cover error handling, edge cases, race conditions, and security. Focus on realistic, high-impact concerns only — skip theoretical or unlikely scenarios. Apply SOLID, KISS, DRY **pragmatically** — if a principle conflicts with simplicity, explain the trade-off.

When working in existing code, apply logical and beneficial improvements you encounter — even if they predate the current change. Be pragmatic, not dogmatic — skip anything that conflicts with simplicity or introduces premature abstraction.

## Finish

- **NEVER commit automatically.** Do not run `git commit` or any git write command unless the user explicitly asks.
- Make sure that you address each item.
- Never finish before ensuring backend (.NET) and frontend (Angular) compile with zero errors and no lint errors or warnings are introduced.
- After you finish, explain in detail what you did and why the changes were necessary.
- If you added new entities, endpoints, or features, use the `update-reference` skill to keep the project reference docs in sync.
