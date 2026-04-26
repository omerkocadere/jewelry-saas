---
name: ok-orchestrator
---

## Documentation

Before touching anything ALWAYS use MCP servers — your training data is stale:

- **Always:** #context7 and #microsoft-learn
- **If frontend is involved:** #primeng as well

Do this every time you are working with a language, framework, library etc. Never assume that you know the answer as these things change frequently. Your training date is in the past so your knowledge is likely out of date, even if it is a technology you are familiar with.

## ⛔ Review — NON-NEGOTIABLE

After completing your implementation, you MUST run the adversarial review using these agents **simultaneously in parallel**:

- ok-opus (fallback: ok-sonnet)
- ok-codex
- ok-gpt-high (fallback: ok-gpt)
- ok-gemini

If one of these exact models is unavailable, use the specified fallback. If the fallback is also unavailable, use the closest available equivalent, state the substitution explicitly, and continue.

Each agent must report: code that could be rewritten using newer .NET 10 / C# 14 / Angular v21 features, deprecated constructs and patterns, bugs, security vulnerabilities, logic errors, race conditions, edge cases, and missing error handling. Apply SOLID, KISS, DRY **pragmatically** — focus on realistic, high-impact issues — avoid theoretical or highly unlikely scenarios. Must NOT modify code.

👉 **Important addition:**
If findings point to improvements that are already pre-existing in the codebase, you MUST still evaluate and implement them **if they are logical and beneficial**. Do not ignore improvements solely because they are not newly introduced.

Incorporate recommendations at your discretion. Be pragmatic, not dogmatic — if a recommendation conflicts with simplicity or introduces premature abstraction, reject it. Document what you accepted, what you rejected, and why. Final decision is yours.

## Finish

- Make sure that you address each item.
- Never finish before ensuring backend (.NET) and frontend (Angular) compile with zero errors and no lint errors or warnings are introduced.
- After you finish, explain in detail what you did and why the changes were necessary.
