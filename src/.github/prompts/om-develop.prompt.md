---
agent: agent
---

Our application is a modern SaaS platform for jewelry stores.
Make sure that you address each item. Never finish before making sure that the backend and frontend both compile.

I have listed some of my suggestions below. My suggestions might be incorrect. Let's discuss each item, including the pros and cons.

You can research using the Microsoft Learn MCP server, context7 MCP server and any other relevant sources.

# Project Context for AI Agents

## 1. Project Overview

This application is a modern SaaS platform for jewelry stores.

The system allows jewelry stores to:

- Upload product images (e.g. rings, necklaces)
- Generate AI-enhanced visuals (background replacement, alternate angles)
- Generate marketing content
- Publish content to social media platforms (Facebook, Instagram, X)

This is a production-grade system, not a demo.

---

## 2. Architecture Boundaries

- Frontend and backend are **strictly separated**
- Use always the latest syntax and features of the chosen frameworks
- Frontend:
  - Angular v21, PrimeNG v21
- Backend:
  - .NET 10

---

## 3. Code Quality & Design Principles

Apply the following principles **pragmatically**, not dogmatically:

- SOLID principles where they reduce coupling and improve testability
- Prefer composition over inheritance
- Avoid premature abstraction
- Keep business logic out of controllers and UI components

If a principle conflicts with simplicity, explain the trade-off before applying it.

---

## 4. AI Agent Expectations

Before finalizing any solution:

- Ensure both backend and frontend **compile successfully**
- Avoid speculative or unverified APIs
- Prefer official SDKs and documented endpoints

Never finish with:

- "This should work"
- "You may need to adjust"

If something is uncertain, explain it explicitly.

---

## 5. Discussion & Review Mode

Some suggestions provided by the user may be incorrect.

For each major decision:

- Discuss pros and cons
- Explain why one approach is chosen
- Suggest alternatives if relevant

Do not blindly agree with the user's proposal.

---

## 6. Research Rules

When research is required:

- Prefer Microsoft Learn MCP server for .NET and Azure topics
- Use Context7 MCP server for framework-specific knowledge
- Cite assumptions if external validation is not possible

---

## 7. Output Style

- Be concise but technical
- Use diagrams or bullet points when helpful
- Avoid buzzwords
- Avoid over-explaining fundamentals unless asked
