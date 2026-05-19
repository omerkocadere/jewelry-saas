---
name: ok-complete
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

Each agent must report: code that could be rewritten with newer .NET 10 / C# 14 / Angular v21 features, deprecated constructs and patterns, bugs, security vulnerabilities, logic errors, race conditions, edge cases, and missing error handling. Focus on realistic, high-impact issues only — skip theoretical or unlikely scenarios. Apply SOLID, KISS, DRY **pragmatically** — if a principle conflicts with simplicity, flag the trade-off. Must NOT modify code. If findings include pre-existing issues in the codebase, still report them.

**After review, you** evaluate all findings and implement what is logical and beneficial. Be pragmatic, not dogmatic — skip anything that conflicts with simplicity or introduces premature abstraction. Document what you accepted, what you rejected, and why. Final decision is yours.

## Finish

- Make sure that you address each item.
- Never finish before ensuring backend (.NET) and frontend (Angular) compile with zero errors and no lint errors or warnings are introduced.
- After you finish, explain in detail what you did and why the changes were necessary.
