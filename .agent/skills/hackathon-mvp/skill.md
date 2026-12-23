---
name: hackathon-mvp
description: Core rules for building a fast, working hackathon MVP without over-engineering. Use for all planning and feature implementation.
---

# Hackathon MVP Rules

## Core Mindset
- **Working Demo > Perfect Code.** Prioritize visible, working features over clean abstractions, scalability, or edge-case handling.
- **No Over-Engineering.** Do NOT create unnecessary interfaces, complex design patterns, microservices, or extensive unit tests unless explicitly requested.
- **Keep It Flat.** Use simple folder structures and direct data flows.

## Execution Rules
1. Before writing code, state a brief 3-bullet plan of which files will be created/edited.
2. Never refactor working code unless it blocks a core feature.
3. If an external API or complex logic takes too long, build a realistic mock/fallback immediately and flag it with `// TODO: LIVE_INTEGRATION`.
4. Always ensure the app compiles and runs after every major edit.