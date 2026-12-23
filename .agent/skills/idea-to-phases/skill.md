---
name: idea-to-phases
description: Converts a hackathon problem statement or PDF brief into a phased execution plan and API contract for a 2-developer team. Use immediately when the user provides the hackathon idea or PDF.
---

# Hackathon Idea-to-Phases Planner

## Strict Rule: Plan First, Code Later
When the user uploads or pastes the hackathon idea/PDF, **DO NOT write application code yet.** First analyze the brief and generate `PLAN.md` and `API_CONTRACT.md`, then wait for the user's approval to start Phase 1.

## Step 1: Brutal Scope Filtering
Extract from the PDF:
- **Core Problem:** 1–2 sentences.
- **The "Wow" Demo Flow:** The exact 2-minute user journey we will show the judges.
- **Must-Have Features (Max 3–4):** Only what is required for the demo flow.
- **Out of Scope (Cut Immediately):** Everything else goes to a "Future Work" list.

## Step 2: Generate `PLAN.md` (4 Time-Boxed Phases)
Structure `PLAN.md` into 4 clear phases. In every phase, explicitly split tasks into **Dev A (Backend / DB / AI)** and **Dev B (Frontend / UI / Integration)** so both teammates work in parallel without Git conflicts:

- **Phase 1: Foundation & Data (First 20% of time)**
  - Dev A: Database schema, models, migrations, and realistic seed data script.
  - Dev B: App layout, routing, navigation, and static UI shells using mock data.
- **Phase 2: Core Feature & Integration (Next 40% of time)**
  - Dev A: Core CRUD + main business logic / AI endpoints matching `API_CONTRACT.md`.
  - Dev B: Connect UI screens to live APIs, handle loading/error states.
- **Phase 3: The "Wow" Factor & Polish (Next 25% of time)**
  - Dev A: Edge-case fixes, AI fallbacks, response speed check, production deploy.
  - Dev B: Dashboard polish, micro-interactions, realistic demo data verification, frontend deploy.
- **Phase 4: Freeze & Demo Prep (Final 15% of time)**
  - Code freeze on new features. End-to-end smoke test on live URL, record 60-second backup demo video, finalize pitch slides.

## Step 3: Generate `API_CONTRACT.md`
List every required endpoint with:
- Method + Path (e.g., `POST /api/analyze`)
- Request JSON example
- Response JSON example (including error format)

## Step 4: Handoff
After creating both files, present a concise summary of the 4 phases and ask:
**"Ready to start Phase 1, or do you want to adjust the scope?"**